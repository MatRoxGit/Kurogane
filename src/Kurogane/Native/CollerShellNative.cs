using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Kurogane.Native;

/// <summary>
/// Coller en déléguant au shell, pour ce qui n'est pas un chemin de
/// fichier.
///
/// Le 29 novembre, un copier fait sur la machine hôte et collé dans la
/// machine virtuelle n'arrivait pas : « Coller » restait gris. La raison
/// n'était pas dans Kurogane. Un transfert entre un hôte et son invité ne
/// PEUT pas poser de <c>CF_HDROP</c> — le fichier n'existe sur aucun
/// disque de l'invité, il n'y a donc aucun chemin à annoncer.
/// L'hyperviseur annonce à la place <c>FileGroupDescriptorW</c> et
/// <c>FileContents</c>, les « fichiers virtuels » : un descripteur, puis
/// un flux à lire. C'est le même mécanisme qu'une copie depuis un .zip ou
/// une pièce jointe de messagerie.
///
/// Décoder ces formats à la main serait long et sans fin : les
/// répertoires dans le descripteur, les flux par <c>IStream</c> ou par
/// <c>IStorage</c>, les noms à chemin relatif, les conflits à arbitrer.
/// Or coller, pour le shell, EST un dépôt : la même opération que lâcher
/// les fichiers sur le dossier. On lui demande donc la cible de dépôt du
/// dossier de destination et on lui passe l'objet du presse-papiers tel
/// quel. Il fait le reste — tous les formats, sa progression, ses
/// questions de remplacement.
///
/// Ce n'est pas un contournement de machine virtuelle : c'est ce qui fait
/// marcher, du même coup, le collage depuis une archive et depuis un
/// courriel.
/// </summary>
internal static class CollerShellNative
{
    // ------------------------------------------------------------ interop

    private static readonly Guid IdDossier =
        new("000214E6-0000-0000-C000-000000000046");   // IID_IShellFolder

    private static readonly Guid IdCible =
        new("00000122-0000-0000-C000-000000000046");   // IID_IDropTarget

    /// <summary>
    /// IShellFolder, déclarée jusqu'à <c>CreateViewObject</c> — la
    /// sixième de la table virtuelle. L'ordre est ce qui compte : on peut
    /// s'arrêter après la méthode dont on a besoin, pas en sauter une.
    /// </summary>
    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        [PreserveSig] int ParseDisplayName(IntPtr fenetre, IntPtr contexte,
                                           [MarshalAs(UnmanagedType.LPWStr)] string nom,
                                           out uint consommes, out IntPtr pidl,
                                           ref uint attributs);
        [PreserveSig] int EnumObjects(IntPtr fenetre, uint drapeaux, out IntPtr enumeration);
        [PreserveSig] int BindToObject(IntPtr pidl, IntPtr contexte, ref Guid riid,
                                       out IntPtr objet);
        [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr contexte, ref Guid riid,
                                        out IntPtr objet);
        [PreserveSig] int CompareIDs(IntPtr parametre, IntPtr un, IntPtr deux);
        [PreserveSig] int CreateViewObject(IntPtr fenetre, ref Guid riid, out IntPtr objet);
    }

    [ComImport, Guid("00000122-0000-0000-C000-000000000046"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDropTarget
    {
        [PreserveSig] int DragEnter(IDataObject donnees, uint touches,
                                    POINT point, ref uint effet);
        [PreserveSig] int DragOver(uint touches, POINT point, ref uint effet);
        [PreserveSig] int DragLeave();
        [PreserveSig] int Drop(IDataObject donnees, uint touches,
                               POINT point, ref uint effet);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHGetDesktopFolder(
        [MarshalAs(UnmanagedType.Interface)] out IShellFolder racine);

    [DllImport("ole32.dll", PreserveSig = false)]
    private static extern void OleGetClipboard(
        [MarshalAs(UnmanagedType.Interface)] out IDataObject donnees);

    private const uint EffetCopie        = 0x00000001;   // DROPEFFECT_COPY
    private const uint EffetDeplacement  = 0x00000002;   // DROPEFFECT_MOVE

    // L'état des touches est ce qui dit à la cible lequel des deux effets
    // appliquer : Ctrl pour copier, Maj pour déplacer. C'est ainsi que
    // l'Explorateur traduit son « Coller » en dépôt.
    private const uint ToucheGauche = 0x0001;   // MK_LBUTTON
    private const uint ToucheMaj    = 0x0004;   // MK_SHIFT
    private const uint ToucheCtrl   = 0x0008;   // MK_CONTROL

    // --------------------------------------------------------------- API

    /// <summary>
    /// Dépose le contenu du presse-papiers dans ce dossier.
    ///
    /// Retourne vrai si le shell a accepté le dépôt. Faux signifie qu'il a
    /// refusé ce contenu pour ce dossier — pas qu'une erreur s'est
    /// produite : un presse-papiers de texte n'a rien à déposer.
    ///
    /// À appeler sur le fil d'interface, qui est en appartement cloisonné :
    /// la cible de dépôt peut afficher des fenêtres.
    /// </summary>
    internal static bool Coller(string dossier, IntPtr poignee, bool couper)
    {
        IShellFolder? racine = null;
        object? brut = null;
        IDropTarget? depot = null;
        IDataObject? donnees = null;
        IntPtr pidl = IntPtr.Zero;

        try
        {
            OleGetClipboard(out donnees);
            if (donnees is null) return false;

            SHGetDesktopFolder(out racine);

            uint attributs = 0;

            if (racine.ParseDisplayName(poignee, IntPtr.Zero, dossier,
                                        out _, out pidl, ref attributs) < 0
                || pidl == IntPtr.Zero)
                return false;

            var iid = IdDossier;

            if (racine.BindToObject(pidl, IntPtr.Zero, ref iid,
                                    out IntPtr pointeurDossier) < 0
                || pointeurDossier == IntPtr.Zero)
                return false;

            brut = Marshal.GetObjectForIUnknown(pointeurDossier);
            Marshal.Release(pointeurDossier);

            if (brut is not IShellFolder cible) return false;

            iid = IdCible;

            if (cible.CreateViewObject(poignee, ref iid,
                                       out IntPtr pointeurCible) < 0
                || pointeurCible == IntPtr.Zero)
                return false;

            depot = (IDropTarget)Marshal.GetObjectForIUnknown(pointeurCible);
            Marshal.Release(pointeurCible);

            uint touches = ToucheGauche | (couper ? ToucheMaj : ToucheCtrl);
            uint effet = couper ? EffetDeplacement : EffetCopie;

            var point = new POINT();

            // DragEnter avant Drop : la cible n'est pas tenue d'accepter un
            // dépôt qu'elle n'a pas vu arriver, et c'est là qu'elle dit si
            // elle veut de ce contenu.
            if (depot.DragEnter(donnees, touches, point, ref effet) < 0)
                return false;

            if (effet == 0)
            {
                depot.DragLeave();
                return false;
            }

            return depot.Drop(donnees, touches, point, ref effet) >= 0;
        }
        catch (Exception)
        {
            // Une cible de dépôt tierce mal écrite ne doit pas emporter
            // l'explorateur : on renonce au collage, pas à la session.
            return false;
        }
        finally
        {
            if (depot is not null) Marshal.ReleaseComObject(depot);
            if (brut is not null) Marshal.ReleaseComObject(brut);
            if (racine is not null) Marshal.ReleaseComObject(racine);
            if (donnees is not null) Marshal.ReleaseComObject(donnees);

            if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
        }
    }
}
