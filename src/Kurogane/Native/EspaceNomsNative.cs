using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Kurogane.Native;

/// <summary>Un élément de l'espace de noms du shell.</summary>
internal sealed record ElementShell(
    string Nom,
    string Analyse,
    string Chemin,
    bool Dossier,
    bool Cachee)
{
    /// <summary>Vrai quand l'élément n'a aucun équivalent sur le disque.</summary>
    public bool Virtuel => Chemin.Length == 0;
}

/// <summary>
/// L'espace de noms du shell, lu par COM.
///
/// « Ce PC », « Réseau », la corbeille, le panneau de configuration : ce
/// que l'utilisateur ouvre comme des dossiers sans que ç'en soient. La
/// sonde du 29 novembre a montré que l'énumération fonctionne partout, et
/// surtout ce qui décide de l'architecture : au panneau de configuration
/// et dans les bibliothèques, <b>aucun élément n'a de chemin de
/// fichier</b>.
///
/// D'où la notion de <i>nom d'analyse</i> : la chaîne que le shell sait
/// retransformer en élément. Pour un fichier c'est son chemin ; pour le
/// reste, une forme interne comme <c>::{20D04FE0-…}</c>. C'est elle qu'il
/// faut transporter pour naviguer, et non le chemin.
/// </summary>
internal static class EspaceNomsNative
{
    private static readonly Guid IdElement =
        new("43826d1e-e718-42ee-bc55-a1e261c37bfe");   // IID_IShellItem

    private static readonly Guid IdEnumeration =
        new("70629033-e363-4a28-a567-0db78006e6d7");   // IID_IEnumShellItems

    private static readonly Guid IdEnumerer =
        new("94f60519-2850-4924-aa5a-d15e84868039");   // BHID_EnumItems

    private const uint NomAffiche    = 0x00000000;     // SIGDN_NORMALDISPLAY
    private const uint NomAnalyse    = 0x80028000;     // SIGDN_DESKTOPABSOLUTEPARSING
    private const uint CheminFichier = 0x80058000;     // SIGDN_FILESYSPATH

    private const uint EstDossier = 0x20000000;        // SFGAO_FOLDER
    private const uint EstCachee  = 0x00080000;        // SFGAO_HIDDEN

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr contexte, ref Guid bhid,
                                        ref Guid riid, out IntPtr objet);
        [PreserveSig] int GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint forme, out IntPtr nom);
        [PreserveSig] int GetAttributes(uint masque, out uint attributs);
        [PreserveSig] int Compare(IShellItem autre, uint indice, out int ordre);
    }

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig] int Next(uint nombre, out IShellItem element, out uint obtenus);
        [PreserveSig] int Skip(uint nombre);
        [PreserveSig] int Reset();
        [PreserveSig] int Clone(out IEnumShellItems copie);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        string chemin, IntPtr contexte,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem element);

    private static string Nom(IShellItem element, uint forme)
    {
        if (element.GetDisplayName(forme, out IntPtr brut) < 0) return "";

        string valeur = Marshal.PtrToStringUni(brut) ?? "";
        Marshal.FreeCoTaskMem(brut);

        return valeur;
    }

    private static ElementShell Decrire(IShellItem element)
    {
        element.GetAttributes(EstDossier | EstCachee, out uint attributs);

        return new ElementShell(
            Nom: Nom(element, NomAffiche),
            Analyse: Nom(element, NomAnalyse),
            Chemin: Nom(element, CheminFichier),
            Dossier: (attributs & EstDossier) != 0,
            Cachee: (attributs & EstCachee) != 0);
    }

    /// <summary>
    /// L'élément désigné par un nom d'analyse, ou <c>null</c> si le shell
    /// ne le reconnaît pas.
    /// </summary>
    internal static ElementShell? Element(string analyse)
    {
        IShellItem? element = null;

        try
        {
            SHCreateItemFromParsingName(analyse, IntPtr.Zero, IdElement, out element);
            return Decrire(element);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (element is not null) Marshal.ReleaseComObject(element);
        }
    }

    /// <summary>Les enfants d'un nœud.</summary>
    internal static IReadOnlyList<ElementShell> Enfants(string analyse,
                                                        int maximum = 4000)
    {
        var trouves = new List<ElementShell>();

        IShellItem? racine = null;
        IEnumShellItems? enumeration = null;

        try
        {
            SHCreateItemFromParsingName(analyse, IntPtr.Zero, IdElement, out racine);

            var bhid = IdEnumerer;
            var iid = IdEnumeration;

            if (racine.BindToHandler(IntPtr.Zero, ref bhid, ref iid,
                                     out IntPtr pointeur) < 0
                || pointeur == IntPtr.Zero)
                return trouves;

            enumeration = (IEnumShellItems)Marshal.GetObjectForIUnknown(pointeur);
            Marshal.Release(pointeur);

            while (trouves.Count < maximum
                   && enumeration.Next(1, out IShellItem element, out uint obtenus) == 0
                   && obtenus == 1)
            {
                try { trouves.Add(Decrire(element)); }
                finally { Marshal.ReleaseComObject(element); }
            }
        }
        catch (Exception)
        {
            // Nœud inconnu de cette version de Windows, ou refusé. Une
            // liste vide vaut mieux qu'une fenêtre qui ne s'ouvre pas.
        }
        finally
        {
            if (enumeration is not null) Marshal.ReleaseComObject(enumeration);
            if (racine is not null) Marshal.ReleaseComObject(racine);
        }

        return trouves;
    }

    /// <summary>
    /// La chaîne des parents jusqu'à la racine, du plus proche au plus
    /// lointain. Sert au fil d'Ariane, qui ne peut pas découper un nom
    /// d'analyse comme il découpe un chemin.
    /// </summary>
    internal static IReadOnlyList<ElementShell> Ascendance(string analyse)
    {
        var chaine = new List<ElementShell>();

        IShellItem? courant = null;

        try
        {
            SHCreateItemFromParsingName(analyse, IntPtr.Zero, IdElement, out courant);

            // Garde-fou : une hiérarchie cyclique ferait boucler sans fin.
            for (int profondeur = 0; profondeur < 32; profondeur++)
            {
                if (courant.GetParent(out IShellItem parent) < 0 || parent is null)
                    break;

                Marshal.ReleaseComObject(courant);
                courant = parent;

                chaine.Add(Decrire(courant));
            }
        }
        catch (Exception)
        {
            // Pas de parent lisible : le fil d'Ariane se contentera du nœud.
        }
        finally
        {
            if (courant is not null) Marshal.ReleaseComObject(courant);
        }

        return chaine;
    }
}
