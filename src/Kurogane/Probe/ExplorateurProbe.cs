using System.Runtime.InteropServices;
using System.Text;
using Kurogane.Core;
using Microsoft.Win32;

namespace Kurogane.Probe;

/// <summary>
/// Sonde le remplacement de l'Explorateur comme gestionnaire de dossiers —
/// LECTURE SEULE.
///
/// Elle existe avant l'explorateur lui-même, et c'est volontaire. Devenir le
/// gestionnaire par défaut des dossiers passe par des associations que
/// Microsoft protège au niveau du noyau depuis 2024 : le User Choice
/// Protection Driver, `ucpd.sys`, qui nous a déjà bloqués sur les widgets de
/// la barre des tâches. Si la voie est fermée, mieux vaut le savoir avant
/// d'écrire l'application que de le découvrir une fois celle-ci terminée.
///
/// Aucune écriture, aucune élévation requise.
/// </summary>
internal static class ExplorateurProbe
{
    private sealed record Cible(string Libelle, RegistryKey Ruche, string Chemin, string? Valeur);

    /// <summary>
    /// CLSID du dossier « Ce PC ». C'est lui que Win+E ouvre, et c'est par sa
    /// sous-clé `opennewwindow` que des outils tiers détournent le raccourci.
    /// </summary>
    private const string ClsidCePc = "{52205fd8-5dfb-447d-801a-d0b52f2e83e1}";

    /// <summary>
    /// Chemin de la surcharge utilisateur du gestionnaire de dossiers, par
    /// niveaux : il faut savoir lesquels on crée pour ne défaire que ceux-là.
    /// </summary>
    private static string[] Niveaux(string classe) => new[]
    {
        @"Software\Classes",
        $@"Software\Classes\{classe}",
        $@"Software\Classes\{classe}\shell",
        $@"Software\Classes\{classe}\shell\open",
        $@"Software\Classes\{classe}\shell\open\command",
    };


    /// <summary>
    /// Ce que l'essai écrit. Ce n'est pas un marqueur fantaisiste : c'est le
    /// comportement actuel de Windows, écrit explicitement. Si le nettoyage
    /// échouait, ouvrir un dossier continuerait de fonctionner exactement
    /// comme avant. L'essai ne mesure que si l'écriture tient, pas si elle
    /// change quelque chose.
    /// </summary>
    private const string Temoin = "\"C:\\Windows\\Explorer.exe\" \"%1\"";

    internal static int Executer(Journal journal)
    {
        journal.Step("Gestionnaire de dossiers");
        journal.Info("Qui ouvre un dossier aujourd'hui, et où est-ce écrit.");
        journal.Blank();

        var cibles = new[]
        {
            new Cible("Dossier — surcharge utilisateur", Registry.CurrentUser,
                @"Software\Classes\Directory\shell\open\command", null),
            new Cible("Dossier — machine", Registry.LocalMachine,
                @"Software\Classes\Directory\shell\open\command", null),
            new Cible("Folder — surcharge utilisateur", Registry.CurrentUser,
                @"Software\Classes\Folder\shell\open\command", null),
            new Cible("Folder — machine", Registry.LocalMachine,
                @"Software\Classes\Folder\shell\open\command", null),
            new Cible("Verbe par défaut d'un dossier", Registry.LocalMachine,
                @"Software\Classes\Directory\shell", null),
            new Cible("Win+E — surcharge utilisateur", Registry.CurrentUser,
                $@"Software\Classes\CLSID\{ClsidCePc}\shell\opennewwindow\command", null),
            new Cible("Win+E — machine", Registry.LocalMachine,
                $@"Software\Classes\CLSID\{ClsidCePc}\shell\opennewwindow\command", null),
        };

        foreach (var c in cibles) Lire(journal, c);

        journal.Blank();
        return Ucpd(journal);
    }

    private static void Lire(Journal journal, Cible c)
    {
        using var cle = c.Ruche.OpenSubKey(c.Chemin);

        string ruche = ReferenceEquals(c.Ruche, Registry.CurrentUser) ? "HKCU" : "HKLM";

        if (cle is null)
        {
            // Absente n'est pas anormal : une surcharge utilisateur n'existe
            // que si quelqu'un l'a posée. C'est justement l'endroit où l'on
            // écrirait, et son absence se restaure par une suppression.
            journal.Info($"  {c.Libelle}");
            journal.Info($"      {ruche}\\{c.Chemin}");
            journal.Info("      (absente)");
            return;
        }

        object? v = cle.GetValue(c.Valeur);

        journal.Info($"  {c.Libelle}");
        journal.Info($"      {ruche}\\{c.Chemin}");
        journal.Info($"      {v?.ToString() ?? "(pas de valeur par défaut)"}");

        var sous = cle.GetSubKeyNames();
        if (sous.Length > 0)
            journal.Info($"      sous-clés : {string.Join(", ", sous)}");
    }

    /// <summary>
    /// État du User Choice Protection Driver. C'est lui qui décide si
    /// l'ambition « remplacer l'Explorateur » est tenable.
    /// </summary>
    private static int Ucpd(Journal journal)
    {
        journal.Step("User Choice Protection Driver");

        using var service = Registry.LocalMachine.OpenSubKey(
            @"SYSTEM\CurrentControlSet\Services\UCPD");

        if (service is null)
        {
            journal.Ok("ucpd.sys absent de cette installation.");
            journal.Info("Les associations ne sont pas protégées au niveau du noyau.");
            journal.Blank();
            journal.Info("Voie du remplacement : ouverte, sous réserve d'un essai réel.");
            return 0;
        }

        int demarrage = Convert.ToInt32(service.GetValue("Start", 4));

        string etat = demarrage switch
        {
            0 => "démarrage noyau",
            1 => "démarrage système",
            2 => "automatique",
            3 => "manuel",
            4 => "désactivé",
            _ => $"inconnu ({demarrage})",
        };

        journal.Info($"  Start = {demarrage} — {etat}");

        if (demarrage >= 4)
        {
            journal.Ok("Pilote désactivé : les associations ne sont pas interceptées.");
            journal.Blank();
            journal.Info("Voie du remplacement : ouverte, sous réserve d'un essai réel.");
            return 0;
        }

        journal.Warn("Pilote actif : les écritures d'association peuvent être");
        journal.Warn("interceptées au niveau du noyau, y compris dans HKCU et");
        journal.Warn("y compris en tant qu'administrateur.");
        journal.Blank();
        journal.Info("C'est le même mécanisme qui a bloqué TaskbarDa. Il ne refuse");
        journal.Info("pas toujours : il protège les associations que l'utilisateur");
        journal.Info("est censé choisir lui-même. Seul un essai réel tranche.");
        journal.Blank();
        journal.Info("Essai non destructif : kurogane probe-explorateur --essai");

        return 0;
    }

    /// <summary>
    /// Écrit une surcharge utilisateur du gestionnaire de dossiers, la relit,
    /// puis la défait. C'est le seul moyen de savoir si UCPD intercepte cette
    /// clé-là : l'état du pilote ne le dit pas, et la documentation non plus.
    ///
    /// Trois précautions. La valeur écrite reproduit le comportement actuel
    /// de Windows, donc un nettoyage manqué ne casserait rien. Seuls les
    /// niveaux de clé réellement créés sont supprimés, du plus profond au
    /// plus haut. Et la simulation reste le défaut.
    /// </summary>
    /// <summary>
    /// Les nœuds de l'espace de noms que l'utilisateur ouvre comme des
    /// dossiers, bien qu'ils n'en soient pas — LECTURE SEULE.
    ///
    /// Désigner Kurogane sur <c>Directory\shell</c> ne gouverne que les
    /// dossiers du disque. « Ce PC » et « Réseau » sont des CLSID, avec
    /// chacun leur propre clé <c>shell</c>. Avant d'écrire une source COM
    /// pour les afficher, deux choses sont à établir plutôt qu'à
    /// supposer : lesquels déclarent déjà un verbe, et lesquels se
    /// laissent énumérer par nous.
    /// </summary>
    internal static int Espace(Journal journal)
    {
        var noeuds = new (string Nom, string Clsid, string Analyse)[]
        {
            ("Ce PC",                 "{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
                                      "shell:MyComputerFolder"),
            ("Réseau",                "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}",
                                      "shell:NetworkPlacesFolder"),
            ("Corbeille",             "{645FF040-5081-101B-9F08-00AA002F954E}",
                                      "shell:RecycleBinFolder"),
            ("Panneau de configuration", "{26EE0668-A00A-44D7-9371-BEB064C98683}",
                                      "shell:ControlPanelFolder"),
            ("Accueil",               "{679F85CB-0220-4080-B29B-5540CC05AAB6}",
                                      "shell:::{679f85cb-0220-4080-b29b-5540cc05aab6}"),
            ("Bibliothèques",         "{031E4825-7B94-4DC3-B131-E946B44C8DD5}",
                                      "shell:Libraries"),
        };

        journal.Step("QUI DÉCLARE UN VERBE");
        journal.Info("Un nœud sans verbe par défaut ne nous appellera jamais,");
        journal.Info("quelle que soit la désignation posée sur Directory.");
        journal.Blank();

        foreach (var noeud in noeuds)
        {
            string sous = $@"CLSID\{noeud.Clsid}\shell";

            string? machine = Lecture(Registry.ClassesRoot, sous);
            string? utilisateur = Lecture(Registry.CurrentUser, @"Software\Classes\" + sous);

            journal.Info($"  {noeud.Nom}");
            journal.Info($"      HKCR  {Dire(machine)}");
            journal.Info($"      HKCU  {Dire(utilisateur)}");
        }

        journal.Blank();
        journal.Step("QUI SE LAISSE ÉNUMÉRER");
        journal.Info("Ce que notre source COM pourrait afficher. Un chemin vide");
        journal.Info("signale un élément sans équivalent sur le disque — c'est");
        journal.Info("précisément ce que SourceFichiers ne sait pas traiter.");
        journal.Blank();

        foreach (var noeud in noeuds)
        {
            var enfants = Kurogane.Native.AccesRapideNative.Enfants(noeud.Analyse, 8);

            journal.Info($"  {noeud.Nom} — {enfants.Count} enfant(s) lus");

            foreach (var (nom, chemin) in enfants)
                journal.Info($"      {nom}{(chemin.Length == 0 ? "   (sans chemin)" : "   " + chemin)}");
        }

        return 0;
    }

    // ------------------------------------------------- presse-papiers

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr fenetre);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll")]
    private static extern uint EnumClipboardFormats(uint precedent);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClipboardFormatName(uint format,
        StringBuilder nom, int taille);

    [DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint format);

    /// <summary>Les formats prédéfinis n'ont pas de nom à demander.</summary>
    private static string NomFormat(uint format)
    {
        string? connu = format switch
        {
            1  => "CF_TEXT",
            2  => "CF_BITMAP",
            3  => "CF_METAFILEPICT",
            7  => "CF_OEMTEXT",
            8  => "CF_DIB",
            13 => "CF_UNICODETEXT",
            14 => "CF_ENHMETAFILE",
            15 => "CF_HDROP",
            16 => "CF_LOCALE",
            17 => "CF_DIBV5",
            _  => null,
        };

        if (connu is not null) return connu;

        var tampon = new StringBuilder(260);

        return GetClipboardFormatName(format, tampon, tampon.Capacity) > 0
            ? tampon.ToString()
            : "(sans nom)";
    }

    /// <summary>
    /// Relève ce que le presse-papiers contient réellement — LECTURE SEULE.
    ///
    /// Elle répond à une question précise : pourquoi « Coller » reste gris
    /// après une copie faite hors de la machine. L'hypothèse est qu'un
    /// transfert entre un hôte et sa machine virtuelle ne peut pas poser de
    /// <c>CF_HDROP</c> — le fichier n'existe sur aucun disque de l'invité —
    /// et annonce à la place <c>FileGroupDescriptorW</c> et
    /// <c>FileContents</c>, les fichiers virtuels, comme le fait une copie
    /// depuis un .zip ou une pièce jointe.
    ///
    /// Une hypothèse ne suffit pas pour écrire du code : on énumère.
    /// </summary>
    internal static int PressePapiers(Journal journal)
    {
        journal.Info("=== presse-papiers : formats présents ===");

        // Le presse-papiers appartient à tout le monde : une autre
        // application peut le tenir. Trois tentatives valent mieux qu'un
        // verdict faux.
        bool ouvert = false;

        for (int essai = 0; essai < 3 && !ouvert; essai++)
        {
            ouvert = OpenClipboard(IntPtr.Zero);
            if (!ouvert) System.Threading.Thread.Sleep(80);
        }

        if (!ouvert)
        {
            journal.Warn($"presse-papiers inaccessible (erreur {Marshal.GetLastWin32Error()})");
            return 1;
        }

        int compte = 0;

        try
        {
            uint format = 0;

            while ((format = EnumClipboardFormats(format)) != 0)
            {
                compte++;
                journal.Info($"  {format,-6} {NomFormat(format)}");
            }
        }
        finally
        {
            CloseClipboard();
        }

        if (compte == 0)
        {
            journal.Info("  (vide)");
            return 0;
        }

        journal.Info("");
        journal.Info("=== verdict ===");

        bool hdrop = IsClipboardFormatAvailable(15);

        journal.Info(hdrop
            ? "CF_HDROP présent : Kurogane sait coller ceci."
            : "CF_HDROP ABSENT : Kurogane ne sait pas coller ceci.");

        if (!hdrop)
            journal.Info("Cherche FileGroupDescriptorW et FileContents dans la "
                       + "liste ci-dessus : leur présence confirme des fichiers "
                       + "virtuels, à lire par flux et non par chemin.");

        return 0;
    }

    private static string? Lecture(RegistryKey racine, string sous)
    {
        using var cle = racine.OpenSubKey(sous);
        return cle?.GetValue(null) as string;
    }

    private static string Dire(string? valeur) =>
        valeur is null ? "clé absente" : valeur.Length == 0 ? "(vide)" : valeur;

    internal static int Essai(Journal journal, bool commit)
    {
        string chemin = Niveaux("Directory")[^1];

        journal.Step("Essai d'écriture");
        journal.Info($"cible  : HKCU\\{chemin}");
        journal.Info($"valeur : {Temoin}");
        journal.Blank();
        journal.Info("Cette valeur reproduit le comportement actuel de Windows.");
        journal.Info("Même si le nettoyage échouait, ouvrir un dossier marcherait.");
        journal.Blank();

        if (!commit)
        {
            journal.Step("Simulation");
            journal.Info("Rien n'a été écrit. Ajouter --commit pour mener l'essai.");
            return 0;
        }

        // Quels niveaux existent deja : on ne defera que ce qu'on aura cree.
        var aCreer = new List<string>();
        foreach (var n in Niveaux("Directory"))
        {
            using var k = Registry.CurrentUser.OpenSubKey(n);
            if (k is null) aCreer.Add(n);
        }

        journal.Info($"{aCreer.Count} niveau(x) de clé à créer, "
                   + $"{5 - aCreer.Count} déjà présent(s)");
        journal.Blank();

        string? relu;

        try
        {
            using (var cle = Registry.CurrentUser.CreateSubKey(chemin, writable: true))
            {
                if (cle is null)
                {
                    journal.Error("Création de la clé refusée.");
                    return 1;
                }

                cle.SetValue(null, Temoin, RegistryValueKind.String);
            }

            // Relecture par une ouverture neuve : lire le handle qu'on vient
            // d'ecrire renverrait notre propre valeur en cache, pas celle que
            // le systeme a reellement conservee.
            using var verif = Registry.CurrentUser.OpenSubKey(chemin);
            relu = verif?.GetValue(null) as string;
        }
        catch (Exception ex)
        {
            journal.Error($"{ex.GetType().Name} : {ex.Message}");
            journal.Blank();
            journal.Warn("Écriture refusée — signature d'une interception UCPD.");
            Nettoyer(journal, aCreer);
            return 1;
        }

        journal.Step("Relecture");

        bool tenu = string.Equals(relu, Temoin, StringComparison.Ordinal);

        journal.Info($"attendu : {Temoin}");
        journal.Info($"relu    : {relu ?? "(rien)"}");
        journal.Blank();

        if (tenu) journal.Ok("L'écriture tient. UCPD n'intercepte pas cette clé.");
        else      journal.Warn("L'écriture n'a pas tenu — interception probable.");

        Nettoyer(journal, aCreer);

        journal.Blank();

        if (tenu)
        {
            journal.Info("Voie du remplacement : ouverte sur la surcharge utilisateur.");
            journal.Info("Reste à vérifier que le shell la respecte réellement à");
            journal.Info("l'ouverture d'un dossier — une clé acceptée n'est pas une");
            journal.Info("clé honorée. C'est la même leçon que les attributs DWM.");
        }
        else
        {
            journal.Info("L'explorateur Kurogane restera une application lancée à la");
            journal.Info("main. C'est une limite de Windows, pas du projet.");
        }

        return 0;
    }

    internal static string CheminPreuve => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Kurogane", "preuve-ouverture.txt");

    /// <summary>
    /// Relais appelé par le shell quand la surcharge est en place. Il note le
    /// chemin reçu, puis ouvre le dossier avec l'Explorateur.
    ///
    /// Ce second geste n'est pas de la politesse : il garantit qu'une
    /// surcharge oubliée en place ne casse rien. Les dossiers continuent de
    /// s'ouvrir, simplement en passant par nous. Même principe que la valeur
    /// témoin de l'essai d'écriture.
    /// </summary>
    internal static int Preuve(string? chemin)
    {
        try
        {
            string f = CheminPreuve;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(f)!);
            System.IO.File.AppendAllText(f,
                $"{DateTime.Now:O}\t{chemin ?? "(aucun chemin)"}{Environment.NewLine}");
        }
        catch
        {
            // Une preuve qu'on n'arrive pas a ecrire ne doit pas empecher le
            // dossier de s'ouvrir.
        }

        if (!string.IsNullOrWhiteSpace(chemin))
        {
            try
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{chemin}\"")
                    { UseShellExecute = true });
            }
            catch { }
        }

        return 0;
    }

    private sealed record Ecriture(string Cle, string? Nom, string Valeur);

    private enum Mode { ShellExecute, DoubleClic, WinE }

    private sealed record Strategie(string Nom, string Explication,
                                    Ecriture[] Ecritures, Mode Essai);

    /// <summary>
    /// Essai fonctionnel : quelle clé, s'il en est une, gouverne réellement
    /// l'ouverture d'un dossier ?
    ///
    /// Trois stratégies, parce qu'elles visent des clés différentes. La
    /// première version de cette sonde testait la même clé trois fois et en
    /// tirait un verdict sur trois mécanismes — l'erreur est corrigée ici.
    ///
    /// Chaque stratégie est posée, essayée, puis défaite avant la suivante :
    /// deux surcharges simultanées rendraient le résultat inattribuable.
    /// </summary>
    internal static int Ouverture(Journal journal, bool commit)
    {
        string exe = Environment.ProcessPath ?? "kurogane.exe";
        string commande = $"\"{exe}\" preuve-ouverture \"%1\"";

        const string Verbe = "kurogane";
        const string ClasseCePc = ClsidCePc;

        var strategies = new[]
        {
            new Strategie(
                "A — verbe « open » sur Directory et Folder",
                "La voie classique des associations de fichiers.",
                new[]
                {
                    new Ecriture($@"Software\Classes\Directory\shell\open\command", null, commande),
                    new Ecriture($@"Software\Classes\Folder\shell\open\command",    null, commande),
                },
                Mode.ShellExecute),

            new Strategie(
                "B — verbe par défaut personnalisé sur Directory",
                "HKLM déclare « none » comme verbe par défaut : écrire un verbe "
              + "sans le désigner ne sert peut-être à rien.",
                new[]
                {
                    new Ecriture($@"Software\Classes\Directory\shell", null, Verbe),
                    new Ecriture($@"Software\Classes\Directory\shell\{Verbe}", null, "Ouvrir avec Kurogane"),
                    new Ecriture($@"Software\Classes\Directory\shell\{Verbe}\command", null, commande),
                },
                Mode.DoubleClic),

            new Strategie(
                "C — Win+E par le CLSID de « Ce PC »",
                "Win+E ne passe pas par les associations mais par la sous-clé "
              + "opennewwindow de ce CLSID.",
                new[]
                {
                    new Ecriture($@"Software\Classes\CLSID\{ClasseCePc}\shell\opennewwindow\command",
                        null, commande),
                },
                Mode.WinE),
        };

        journal.Step("Essai d'ouverture");
        journal.Info($"relais : {commande}");
        journal.Blank();
        journal.Info("Le relais note le chemin reçu, puis ouvre le dossier avec");
        journal.Info("l'Explorateur : une surcharge oubliée ne casse rien.");
        journal.Blank();

        if (!commit)
        {
            foreach (var st in strategies)
            {
                journal.Info($"  {st.Nom}");
                foreach (var e in st.Ecritures)
                    journal.Info($"      HKCU\\{e.Cle} = {e.Valeur}");
            }

            journal.Blank();
            journal.Step("Simulation");
            journal.Info("Rien n'a été écrit. Ajouter --commit pour mener l'essai.");
            return 0;
        }

        var resultats = new List<(string Nom, bool Lue)>();

        foreach (var st in strategies)
        {
            journal.Blank();
            journal.Step(st.Nom);
            journal.Info(st.Explication);
            journal.Blank();

            Vider();
            var crees = Poser(journal, st.Ecritures);

            bool lue = st.Essai switch
            {
                Mode.ShellExecute => EssaiShellExecute(journal),
                Mode.DoubleClic   => EssaiManuel(journal,
                    "Ouvre un dossier par double-clic depuis le BUREAU",
                    "pas depuis une fenêtre d'Explorateur déjà ouverte, qui navigue",
                    "en interne sans repasser par un verbe."),
                _ => EssaiManuel(journal, "Appuie sur Win+E", null, null),
            };

            resultats.Add((st.Nom, lue));

            if (lue) journal.Ok("le relais a été appelé");
            else     journal.Warn("aucune trace");

            Nettoyer(journal, crees);
        }

        Vider();

        journal.Blank();
        journal.Step("Verdict");

        foreach (var (nom, lue) in resultats)
            journal.Info($"  {(lue ? "LUE    " : "ignorée")}  {nom}");

        journal.Blank();

        if (resultats.Any(r => r.Lue))
        {
            journal.Info("Au moins une voie est lue. Le remplacement est possible");
            journal.Info("par là, de façon réversible — c'est du registre HKCU.");
        }
        else
        {
            journal.Info("Aucune des trois n'est lue. L'ouverture d'un dossier est");
            journal.Info("traitée par l'espace de noms du shell, et non par le");
            journal.Info("registre. Remplacer l'Explorateur demanderait alors du COM");
            journal.Info("— IShellFolder — voire une interception, hors périmètre.");
        }

        return 0;
    }

    /// <summary>
    /// Crée les clés nécessaires et écrit les valeurs, en notant quels
    /// niveaux ont été créés pour ne défaire que ceux-là.
    /// </summary>
    private static List<string> Poser(Journal journal, Ecriture[] ecritures)
    {
        var crees = new List<string>();

        foreach (var e in ecritures)
        {
            // Decomposer le chemin pour reperer le premier niveau absent.
            var morceaux = e.Cle.Split('\\');
            string cumul = "";

            foreach (var m in morceaux)
            {
                cumul = cumul.Length == 0 ? m : cumul + "\\" + m;

                using var k = Registry.CurrentUser.OpenSubKey(cumul);
                if (k is null && !crees.Contains(cumul)) crees.Add(cumul);
            }

            try
            {
                using var cle = Registry.CurrentUser.CreateSubKey(e.Cle, writable: true);

                if (cle is null)
                {
                    journal.Error($"création refusée : HKCU\\{e.Cle}");
                    continue;
                }

                cle.SetValue(e.Nom, e.Valeur, RegistryValueKind.String);
                journal.Ok($"posé : HKCU\\{e.Cle}");
            }
            catch (Exception ex)
            {
                journal.Error($"HKCU\\{e.Cle} — {ex.GetType().Name} : {ex.Message}");
            }
        }

        return crees;
    }

    private static bool EssaiShellExecute(Journal journal)
    {
        string dossier = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        journal.Info($"ShellExecute sur {dossier}");

        try
        {
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(dossier) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            journal.Error($"{ex.GetType().Name} : {ex.Message}");
            return false;
        }

        return Attendre(TimeSpan.FromSeconds(4));
    }

    private static bool EssaiManuel(Journal journal, string consigne,
        string? precision1, string? precision2)
    {
        journal.Info(consigne + ", puis reviens ici et Entrée.");
        if (precision1 is not null) journal.Info(precision1);
        if (precision2 is not null) journal.Info(precision2);

        if (!Console.IsInputRedirected) Console.ReadLine();

        return Lire() is not null;
    }

    private static void Vider()
    {
        try { System.IO.File.Delete(CheminPreuve); } catch { }
    }

    private static string? Lire()
    {
        try
        {
            if (!System.IO.File.Exists(CheminPreuve)) return null;
            var t = System.IO.File.ReadAllText(CheminPreuve).Trim();
            return string.IsNullOrWhiteSpace(t) ? null : t;
        }
        catch { return null; }
    }

    /// <summary>
    /// Attend qu'une trace apparaisse. Le relais est un processus séparé :
    /// lire tout de suite reviendrait à conclure avant qu'il ait démarré.
    /// </summary>
    private static bool Attendre(TimeSpan limite)
    {
        var fin = DateTime.UtcNow + limite;

        while (DateTime.UtcNow < fin)
        {
            if (Lire() is not null) return true;
            System.Threading.Thread.Sleep(150);
        }

        return false;
    }

    /// <summary>
    /// Supprime les niveaux créés, du plus profond au plus haut. Un niveau
    /// préexistant n'est jamais touché : il peut contenir autre chose.
    /// </summary>
    private static void Nettoyer(Journal journal, List<string> crees)
    {
        journal.Step("Nettoyage");

        if (crees.Count == 0)
        {
            journal.Warn("Aucun niveau créé par l'essai — la clé préexistait.");
            journal.Warn("La valeur écrite n'est PAS défaite automatiquement :");
            journal.Warn("supprimer à la main la valeur par défaut de");
            journal.Warn($"HKCU\\{Niveaux("Directory")[^1]} si elle n'y était pas.");
            return;
        }

        for (int i = crees.Count - 1; i >= 0; i--)
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(crees[i], throwOnMissingSubKey: false);
                journal.Ok($"supprimé : HKCU\\{crees[i]}");
            }
            catch (Exception ex)
            {
                journal.Error($"HKCU\\{crees[i]} — {ex.GetType().Name} : {ex.Message}");
            }
        }

        bool propre = true;

        foreach (var c in crees)
        {
            using var reste = Registry.CurrentUser.OpenSubKey(c);
            if (reste is null) continue;

            propre = false;
            journal.Error($"subsiste : HKCU\\{c} — à vérifier à la main");
        }

        if (propre) journal.Ok("état d'origine rétabli");
    }
}
