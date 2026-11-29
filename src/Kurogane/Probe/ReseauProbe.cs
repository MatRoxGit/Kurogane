using System.Runtime.InteropServices;
using Kurogane.Core;

namespace Kurogane.Probe;

/// <summary>
/// Pourquoi « Réseau » est vide chez nous et peuplé chez l'Explorateur —
/// LECTURE SEULE.
///
/// Le 29 novembre, le nœud Réseau de Kurogane n'affichait aucun poste
/// alors que l'Explorateur de Windows, sur la même machine, en montrait
/// un. L'énumération par <c>BHID_EnumItems</c>, qui suffit partout
/// ailleurs, rendait zéro élément en quelques millisecondes.
///
/// Deux explications tiennent la route, et elles appellent des correctifs
/// opposés :
///
/// 1. La découverte réseau est lente et asynchrone. Le dossier Réseau se
///    peuple au fil des réponses, et une énumération immédiate arrive
///    avant tout le monde. Il faudrait alors réessayer, ou demander une
///    initialisation différée.
/// 2. L'énumération par défaut ne demande pas les bons éléments. Les
///    postes de travail sont des « partageables », que
///    <c>SHCONTF_SHAREABLE</c> réclame explicitement.
///
/// Cette sonde les départage en les essayant toutes, et en comptant.
/// Aucune écriture.
/// </summary>
internal static class ReseauProbe
{
    private const string Reseau = "::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}";

    // ------------------------------------------------------------ interop

    private static readonly Guid IdElement =
        new("43826d1e-e718-42ee-bc55-a1e261c37bfe");   // IID_IShellItem

    private static readonly Guid IdDossier =
        new("000214E6-0000-0000-C000-000000000046");   // IID_IShellFolder

    private static readonly Guid IdEnumeration =
        new("70629033-e363-4a28-a567-0db78006e6d7");   // IID_IEnumShellItems

    private static readonly Guid IdEnumerer =
        new("94f60519-2850-4924-aa5a-d15e84868039");   // BHID_EnumItems

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr contexte, ref Guid bhid,
                                        ref Guid riid, out IntPtr objet);
        [PreserveSig] int GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint forme, out IntPtr nom);
        [PreserveSig] int GetAttributes(uint masque, out uint attributs);
        [PreserveSig] int Compare(IntPtr autre, uint indice, out int ordre);
    }

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig] int Next(uint nombre, out IShellItem element, out uint obtenus);
    }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        [PreserveSig] int ParseDisplayName(IntPtr fenetre, IntPtr contexte,
                                           [MarshalAs(UnmanagedType.LPWStr)] string nom,
                                           out uint consommes, out IntPtr pidl,
                                           ref uint attributs);
        [PreserveSig] int EnumObjects(IntPtr fenetre, uint drapeaux,
                                      out IEnumIDList enumeration);
        [PreserveSig] int BindToObject(IntPtr pidl, IntPtr contexte, ref Guid riid,
                                       out IntPtr objet);
    }

    [ComImport, Guid("000214F2-0000-0000-C000-000000000046"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumIDList
    {
        [PreserveSig] int Next(uint nombre, out IntPtr pidl, out uint obtenus);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        string chemin, IntPtr contexte, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem element);

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHGetDesktopFolder(
        [MarshalAs(UnmanagedType.Interface)] out IShellFolder racine);

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHCreateItemWithParent(
        IntPtr pidlParent,
        [MarshalAs(UnmanagedType.Interface)] IShellFolder parent,
        IntPtr pidlEnfant, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem element);

    private const uint NomAffiche = 0x00000000;   // SIGDN_NORMALDISPLAY

    // SHCONTF
    private const uint Dossiers     = 0x0020;
    private const uint NonDossiers  = 0x0040;
    private const uint Caches       = 0x0080;
    private const uint DiffereInit  = 0x0100;   // INIT_ON_FIRST_NEXT
    private const uint Imprimantes  = 0x0200;   // NETPRINTERSRCH
    private const uint Partageables = 0x0400;   // SHAREABLE

    // --------------------------------------------------------------- API

    internal static int Executer(Journal journal)
    {
        journal.Info("=== noeud Réseau : quelle énumération le voit ? ===");
        journal.Info($"nom d'analyse : {Reseau}");
        journal.Info("");

        ParHandler(journal);
        journal.Info("");

        ParHandlerAvecAttente(journal);
        journal.Info("");

        foreach (var (libelle, drapeaux) in new (string, uint)[]
        {
            ("dossiers + non-dossiers",            Dossiers | NonDossiers),
            ("+ init différée",                    Dossiers | NonDossiers | DiffereInit),
            ("+ partageables",                     Dossiers | NonDossiers | Partageables),
            ("+ partageables + init différée",     Dossiers | NonDossiers | Partageables | DiffereInit),
            ("tout",                               Dossiers | NonDossiers | Caches
                                                   | Partageables | Imprimantes | DiffereInit),
        })
            ParDossier(journal, libelle, drapeaux);

        journal.Info("");
        journal.Info("=== lecture ===");
        journal.Info("La stratégie qui compte le poste est celle à retenir.");
        journal.Info("Si AUCUNE ne le voit, la cause n'est pas l'énumération :");
        journal.Info("l'Explorateur garde alors un cache de découverte que");
        journal.Info("l'API ne rend pas, et il faudra chercher ailleurs.");

        return 0;
    }

    /// <summary>La stratégie actuelle : BHID_EnumItems, une passe.</summary>
    private static void ParHandler(Journal journal)
    {
        journal.Info("— A — BHID_EnumItems, une passe (ce que fait Kurogane)");

        var noms = EnumererParHandler(journal);

        Dire(journal, noms);
    }

    /// <summary>
    /// La même, réessayée pendant cinq secondes. Si le compte monte, la
    /// découverte était simplement en retard.
    /// </summary>
    private static void ParHandlerAvecAttente(Journal journal)
    {
        journal.Info("— B — BHID_EnumItems, réessais pendant 5 s");

        for (int essai = 1; essai <= 10; essai++)
        {
            System.Threading.Thread.Sleep(500);

            var noms = EnumererParHandler(null);

            journal.Info($"  t+{essai * 500,4} ms : {noms.Count} élément(s)");

            if (noms.Count > 0)
            {
                Dire(journal, noms);
                return;
            }
        }

        journal.Info("  toujours rien après 5 s");
    }

    private static List<string> EnumererParHandler(Journal? journal)
    {
        var noms = new List<string>();

        IShellItem? racine = null;
        IEnumShellItems? enumeration = null;

        try
        {
            var iid = IdElement;
            SHCreateItemFromParsingName(Reseau, IntPtr.Zero, ref iid, out racine);

            var bhid = IdEnumerer;
            var cible = IdEnumeration;

            int code = racine.BindToHandler(IntPtr.Zero, ref bhid, ref cible,
                                            out IntPtr pointeur);

            journal?.Info($"  BindToHandler : 0x{code:X8}");

            if (code < 0 || pointeur == IntPtr.Zero) return noms;

            enumeration = (IEnumShellItems)Marshal.GetObjectForIUnknown(pointeur);
            Marshal.Release(pointeur);

            while (noms.Count < 200)
            {
                int suite = enumeration.Next(1, out IShellItem element, out uint obtenus);

                if (journal is not null && noms.Count == 0)
                    journal.Info($"  premier Next : 0x{suite:X8}, obtenus {obtenus}");

                if (suite != 0 || obtenus != 1) break;

                try { noms.Add(Nom(element)); }
                finally { Marshal.ReleaseComObject(element); }
            }
        }
        catch (Exception ex)
        {
            journal?.Warn($"  exception : {ex.GetType().Name} — {ex.Message}");
        }
        finally
        {
            if (enumeration is not null) Marshal.ReleaseComObject(enumeration);
            if (racine is not null) Marshal.ReleaseComObject(racine);
        }

        return noms;
    }

    /// <summary>IShellFolder.EnumObjects, qui accepte des drapeaux.</summary>
    private static void ParDossier(Journal journal, string libelle, uint drapeaux)
    {
        journal.Info($"— C — EnumObjects, {libelle} (0x{drapeaux:X4})");

        IShellFolder? bureau = null;
        object? brut = null;
        IEnumIDList? enumeration = null;
        IntPtr pidl = IntPtr.Zero;

        var noms = new List<string>();

        try
        {
            SHGetDesktopFolder(out bureau);

            uint attributs = 0;

            int code = bureau.ParseDisplayName(IntPtr.Zero, IntPtr.Zero, Reseau,
                                               out _, out pidl, ref attributs);

            if (code < 0 || pidl == IntPtr.Zero)
            {
                journal.Warn($"  ParseDisplayName : 0x{code:X8}");
                return;
            }

            var iid = IdDossier;

            code = bureau.BindToObject(pidl, IntPtr.Zero, ref iid, out IntPtr pointeur);

            if (code < 0 || pointeur == IntPtr.Zero)
            {
                journal.Warn($"  BindToObject : 0x{code:X8}");
                return;
            }

            brut = Marshal.GetObjectForIUnknown(pointeur);
            Marshal.Release(pointeur);

            if (brut is not IShellFolder dossier)
            {
                journal.Warn("  pas un IShellFolder");
                return;
            }

            code = dossier.EnumObjects(IntPtr.Zero, drapeaux, out enumeration);

            journal.Info($"  EnumObjects : 0x{code:X8}");

            if (code < 0 || enumeration is null) return;

            while (noms.Count < 200)
            {
                int suite = enumeration.Next(1, out IntPtr enfant, out uint obtenus);

                if (suite != 0 || obtenus != 1 || enfant == IntPtr.Zero) break;

                try
                {
                    var cible = IdElement;

                    SHCreateItemWithParent(IntPtr.Zero, dossier, enfant,
                                           ref cible, out IShellItem element);

                    try { noms.Add(Nom(element)); }
                    finally { Marshal.ReleaseComObject(element); }
                }
                catch (Exception) { noms.Add("(nom illisible)"); }
                finally { Marshal.FreeCoTaskMem(enfant); }
            }
        }
        catch (Exception ex)
        {
            journal.Warn($"  exception : {ex.GetType().Name} — {ex.Message}");
        }
        finally
        {
            if (enumeration is not null) Marshal.ReleaseComObject(enumeration);
            if (brut is not null) Marshal.ReleaseComObject(brut);
            if (bureau is not null) Marshal.ReleaseComObject(bureau);

            if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
        }

        Dire(journal, noms);
    }

    private static void Dire(Journal journal, List<string> noms)
    {
        journal.Info($"  → {noms.Count} élément(s)");

        foreach (string nom in noms.Take(20)) journal.Info($"     {nom}");
    }

    private static string Nom(IShellItem element)
    {
        if (element.GetDisplayName(NomAffiche, out IntPtr brut) < 0) return "(sans nom)";

        string valeur = Marshal.PtrToStringUni(brut) ?? "";
        Marshal.FreeCoTaskMem(brut);

        return valeur;
    }
}
