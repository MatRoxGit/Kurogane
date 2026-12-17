using System.IO;

namespace Kurogane.Explorateur;

/// <summary>
/// Quelle icône du pack pour quelle extension.
///
/// La table vit dans le code et non dans le thème : les noms d'icônes sont
/// déjà les noms de catégories — « texte.ico », « archive.ico » — donc une
/// section de thème n'ajouterait qu'une indirection. Le jour où un thème
/// voudra ses propres catégories, elle s'ajoutera sans rien casser.
///
/// Aucun appel au shell ici. Extraire l'icône réelle d'un fichier coûte un
/// appel système par fichier, et on vient de passer la soirée à ramener le
/// rendu de 671 à 53 ms : ce coût-là sera mesuré avant d'être payé.
/// </summary>
internal static class TypesFichiers
{
    internal const string Generique = "fichier-generique";
    internal const string Dossier   = "dossier";

    private static readonly (string Icone, string[] Extensions)[] Familles =
    {
        ("texte", new[]
            { "txt", "log", "nfo", "md", "markdown", "ini", "cfg", "conf", "toml", "env" }),

        ("document", new[]
            { "doc", "docx", "odt", "rtf", "pages", "wpd", "tex" }),

        ("tableur", new[]
            { "xls", "xlsx", "xlsm", "xlsb", "csv", "tsv", "ods", "numbers" }),

        ("presentation", new[]
            { "ppt", "pptx", "pps", "ppsx", "odp", "key" }),

        ("pdf", new[] { "pdf", "xps", "oxps" }),

        ("archive", new[]
            { "zip", "7z", "rar", "tar", "gz", "tgz", "bz2", "xz", "cab", "jar", "lzh", "zst" }),

        ("image-fichier", new[]
            { "png", "jpg", "jpeg", "jfif", "gif", "bmp", "webp", "tif", "tiff",
              "svg", "ico", "cur", "heic", "heif", "avif", "psd", "ai", "raw",
              "cr2", "nef", "dng" }),

        ("audio", new[]
            { "mp3", "wav", "flac", "ogg", "oga", "opus", "m4a", "aac", "wma",
              "mid", "midi", "aiff", "ape" }),

        ("video-fichier", new[]
            { "mp4", "m4v", "mkv", "avi", "mov", "wmv", "webm", "flv", "mpg",
              "mpeg", "ts", "3gp", "vob" }),

        ("executable", new[]
            { "exe", "msi", "msix", "appx", "com", "scr", "msp", "apk" }),

        ("script", new[]
            { "ps1", "psm1", "psd1", "bat", "cmd", "sh", "bash", "zsh", "vbs",
              "wsf", "ahk" }),

        ("code", new[]
            { "cs", "csproj", "sln", "vb", "fs", "js", "mjs", "cjs", "jsx",
              "ts", "tsx", "py", "pyw", "java", "kt", "c", "h", "cpp", "hpp",
              "cc", "go", "rs", "rb", "php", "lua", "swift", "pl", "r", "dart",
              "html", "htm", "xhtml", "css", "scss", "sass", "less",
              "json", "jsonc", "xml", "xaml", "yml", "yaml", "sql", "gradle",
              "cmake", "make", "dockerfile", "diff", "patch" }),

        ("police", new[] { "ttf", "otf", "ttc", "woff", "woff2", "fon", "fnt", "pfb" }),

        ("image-disque", new[]
            { "iso", "img", "vhd", "vhdx", "vmdk", "wim", "esd", "dmg", "bin", "cue" }),

        ("objets-3d", new[]
            { "obj", "stl", "fbx", "3ds", "dae", "blend", "gltf", "glb", "ply", "step" }),

        // verrou tient lieu d'icône de certificat en attendant la sienne.
        ("verrou", new[] { "cer", "crt", "pem", "pfx", "p12", "p7b", "key", "asc", "gpg" }),

        ("raccourci", new[] { "lnk", "url", "website", "desktop" }),

        ("bibliotheque", new[] { "dll", "sys", "ocx", "drv", "cpl", "ax", "winmd" }),

        ("parametres", new[] { "reg", "inf", "manifest", "config", "plist" }),

        ("base-de-donnees", new[]
            { "db", "db3", "sqlite", "sqlite3", "mdb", "accdb", "dbf", "sdf", "mdf" }),

        ("courriel", new[] { "eml", "msg", "pst", "ost", "mbox", "emlx" }),

        ("calendrier", new[] { "ics", "vcs", "ical" }),

        ("contact", new[] { "vcf", "vcard" }),
    };

    private static readonly Dictionary<string, string> Table = Construire();

    private static Dictionary<string, string> Construire()
    {
        var table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (icone, extensions) in Familles)
            foreach (var ext in extensions)
                table[ext] = icone;   // la dernière famille l'emporte, par construction

        return table;
    }

    /// <summary>
    /// Les nœuds de l'espace de noms, reconnus à leur CLSID.
    ///
    /// Un élément du shell n'a ni extension ni, le plus souvent, de
    /// chemin : le typage par extension ne peut rien en dire, et tout
    /// tombait sur l'icône de dossier. Le CLSID est le seul identifiant
    /// stable qu'il porte, et il est présent dans son nom d'analyse.
    /// </summary>
    private static readonly (string Clsid, string Icone)[] NoeudsConnus =
    {
        ("20D04FE0-3AEA-1069-A2D8-08002B30309D", "ce-pc"),
        ("645FF040-5081-101B-9F08-00AA002F954E", "corbeille-vide"),
        ("F02C1A0D-BE21-4350-88B0-7367FC96EF3C", "reseau"),
        ("031E4825-7B94-4DC3-B131-E946B44C8DD5", "bibliotheque"),
        ("21EC2020-3AEA-1069-A2DD-08002B30309D", "parametres"),
        ("26EE0668-A00A-44D7-9371-BEB064C98683", "parametres"),
        ("5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0", "parametres"),
        ("59031A47-3F72-44A7-89C5-5595FE6B30EE", "utilisateur"),
    };

    /// <summary>Nom de base de l'icône, sans extension de fichier.</summary>
    internal static string Pour(Entree entree)
    {
        // La racine d'un lecteur est un dossier au sens du système, mais
        // pas à l'œil : sous « Ce PC », six dossiers identiques ne disent
        // pas lequel est le disque dur et lequel la clé USB.
        if (Lecteur(entree.Chemin)) return IconeLecteur(entree.Chemin);

        if (entree.Virtuel && Noeud(entree.Chemin) is { } propre) return propre;

        if (entree.EstDossier) return Dossier;

        string ext = entree.Extension;

        return ext.Length > 0 && Table.TryGetValue(ext, out var icone) ? icone : Generique;
    }

    /// <summary>Vrai pour « C:\ » et consorts, pas pour « C:\Windows ».</summary>
    private static bool Lecteur(string chemin) =>
        chemin.Length == 3 && char.IsLetter(chemin[0])
        && chemin[1] == ':' && (chemin[2] == '\\' || chemin[2] == '/');

    /// <summary>
    /// L'icône d'un lecteur selon sa nature.
    ///
    /// Windows distingue ces natures et les montre ; les confondre toutes
    /// sous un même disque perdrait une information que l'utilisateur lit
    /// d'un coup d'œil. Le volet gauche le faisait déjà pour ses racines,
    /// la grille ne le faisait pas.
    ///
    /// Interroger le lecteur peut échouer — un lecteur réseau déconnecté,
    /// un lecteur optique vide — et un listage ne doit pas se briser pour
    /// une icône.
    /// </summary>
    private static string IconeLecteur(string racine)
    {
        try
        {
            return new DriveInfo(racine).DriveType switch
            {
                DriveType.Removable => "cle-usb",
                DriveType.CDRom     => "lecteur-optique",
                DriveType.Network   => "lecteur-reseau",
                DriveType.Ram       => "image-disque",
                _                   => "lecteur",
            };
        }
        catch (Exception)
        {
            return "lecteur";
        }
    }

    private static string? Noeud(string analyse)
    {
        foreach (var (clsid, icone) in NoeudsConnus)
            if (analyse.Contains(clsid, StringComparison.OrdinalIgnoreCase))
                return icone;

        return null;
    }

    /// <summary>Nombre d'extensions reconnues — utile au journal.</summary>
    internal static int Reconnues => Table.Count;

    /// <summary>
    /// Les noms d'icônes utilisés par la table, dossier et générique
    /// compris. Sert à la sonde du pack, qui vérifie qu'ils existent tous.
    /// </summary>
    internal static IEnumerable<string> Noms() =>
        Familles.Select(f => f.Icone)
                .Concat(NoeudsConnus.Select(n => n.Icone))
                .Append("lecteur")
                .Append("cle-usb")
                .Append("lecteur-optique")
                .Append("lecteur-reseau")
                .Append("image-disque")
                .Append(Generique)
                .Append(Dossier)
                .Distinct();
}
