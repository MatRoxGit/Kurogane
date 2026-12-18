using System.IO;
using Kurogane.Core;
using Kurogane.Modules;
using Kurogane.Probe;
using Kurogane.Theme;

namespace Kurogane;

internal static class Program
{
    private const string Version = "0.99.19";

    private static readonly IThemeModule[] Modules =
    {
        new DarkModeModule(),
        new AccentModule(),
        new WallpaperModule(),
        new DesktopIconsModule(),
        new SpecialFoldersModule(),
        new ShellIconsModule(),
        new TaskbarModule(),
        new ExplorateurDefautModule(),
        new DemarrageModule(),
    };

    /// <summary>Les commandes qui ouvrent une fenêtre et n'ont pas besoin d'un terminal.</summary>
    // « installer » n'y figure pas volontairement : la version console
    // pose ses questions dans le terminal, et masquer celui-ci la ferait
    // attendre une réponse que personne ne voit. C'est kuroganew.exe qui
    // ouvre la fenêtre, et il n'a pas de console à masquer.
    private static readonly string[] AvecFenetre = { "explorateur", "barre", "bureau" };

    [STAThread]
    private static int Main(string[] args)
    {
        // Première ligne du programme, avant l'encodage et la déclaration
        // DPI. Windows crée et affiche la console AVANT que notre code
        // démarre : on ne peut que raccourcir son passage, pas l'éviter.
        // Chaque instruction placée avant ce masquage la laisse visible
        // d'autant — et un exécutable à fichier unique s'extrait au
        // premier lancement, ce qui allonge encore le délai.
        if (args.Length > 0
            && AvecFenetre.Contains(args[0].ToLowerInvariant())
            && !args.Contains("--defaut"))
            Kurogane.Native.ConsoleNative.MasquerSiSeule();

        // L'accesseur lève quand il n'y a PAS de console : il appelle
        // SetConsoleOutputCP, qui échoue sans console attachée. Dans la
        // version fenêtrée lancée par le shell, cette ligne tuait donc le
        // processus avant toute chose — sans console pour l'afficher ni
        // journal pour l'enregistrer. Un double-clic sur un dossier ne
        // faisait rien du tout, et rien n'expliquait pourquoi.
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; }
        catch (Exception) { /* pas de console : rien à régler. */ }

        // Avant toute lecture de géométrie : sans cette déclaration, Windows
        // virtualise les coordonnées sur un écran mis à l'échelle et les
        // régions de fenêtre sont posées de travers.
        Kurogane.Native.NativeMethods.DeclarerSensibleAuDpi();

        if (args.Length == 0 || IsHelp(args[0])) { PrintUsage(); return 0; }

        try
        {
            return Aiguiller(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine();
            Console.Error.WriteLine($"ERREUR : {ex.Message}");

            // Dernier filet. Quand Kurogane est l'ouvreur de dossiers, une
            // panne ici laisserait l'utilisateur sans aucun moyen d'ouvrir
            // un dossier — y compris pour aller réparer. Et dans la version
            // fenêtrée, il n'y a ni console ni fenêtre pour le lui dire.
            Repli(args);
            return 1;
        }
    }

    /// <summary>
    /// Rouvre avec l'Explorateur de Windows ce que Kurogane n'a pas su
    /// ouvrir. Silencieux par construction : s'il échoue aussi, insister
    /// n'apporterait rien.
    /// </summary>
    private static void Repli(string[] args)
    {
        try
        {
            if (!args[0].Equals("explorateur", StringComparison.OrdinalIgnoreCase)) return;

            string? dossier = Positionnel(args);
            if (dossier is null) return;

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{dossier}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception) { }
    }

    /// <summary>
    /// L'aiguillage des commandes. Sorti de Main pour qu'un seul endroit
    /// attrape les pannes : le repli vers l'Explorateur doit valoir pour
    /// tout ce qui peut échouer, y compris avant qu'un journal existe.
    /// </summary>
    private static int Aiguiller(string[] args)
    {
        return args[0].ToLowerInvariant() switch
        {
            "apply"    => CmdApply(args),
            "restore"  => CmdRestore(args),
            "list"     => CmdList(),
            "refresh-icons" => CmdRefreshIcons(args),
            "probe-icons" => CmdProbe(args),
            "probe-ownership" => CmdProbeOwnership(args),
            "probe-mun" => CmdProbeMun(args),
            "probe-taskbar" => CmdProbeTaskbar(),
            "probe-taskbar-fenetres" => CmdProbeTaskbarFenetres(),
            "barre" => CmdBarre(args),
            "bureau" => CmdBureau(args),
            "installer" => CmdInstaller(args),
            "desinstaller" => CmdDesinstaller(args),
            "explorateur" => Has(args, "--defaut")
                ? CmdExplorateurDefaut(args)
                : CmdExplorateur(args),
            "probe-chrome" => CmdProbeChrome(args),
            "probe-contraste" => CmdProbeContraste(args),
            "contraste" => CmdContraste(args),
            "probe-explorateur" => CmdProbeExplorateur(args),
            "probe-pack" => CmdProbePack(args),
            "probe-bureau" => CmdProbeBureau(args),
            // Relais appele par le shell pendant l'essai d'ouverture.
            // Sans journal : il doit etre invisible et rapide.
            "preuve-ouverture" => ExplorateurProbe.Preuve(
                args.Length > 1 ? args[1] : null),
            "probe-mun-ecriture" => CmdProbeMunEcriture(args),
            "substituer-mun" => CmdSubstituerMun(args),
            "restaurer-mun" => CmdRestaurerMun(args),
            "etat-mun" => CmdEtatMun(),
            _          => Unknown(args[0]),
        };
    }

    // ---------------------------------------------------------------- apply

    private static int CmdApply(string[] args)
    {
        string? themePath = Flag(args, "--theme");
        bool commit = Has(args, "--commit");

        if (themePath is null)
        {
            Console.Error.WriteLine("Usage : kurogane apply --theme <fichier.json> [--commit]");
            return 2;
        }

        using var journal = new Journal(commit ? "apply" : "simulation");

        var theme = ThemeDefinition.Load(themePath);
        journal.Step($"Thème « {theme.Name} » v{theme.Version}");
        journal.Info($"source : {Path.GetFullPath(themePath)}");
        journal.Blank();

        // 1. Planification — aucune écriture.
        var planned = Planifier(theme, journal);

        if (planned.Count == 0)
        {
            journal.Warn("Aucune modification à appliquer.");
            return 0;
        }

        return Execute(theme.Name, planned, commit, journal,
                       j => Notifier(theme, j));
    }

    /// <summary>
    /// Prévient le système après l'écriture : notification au shell, fond
    /// d'écran reposé, cache d'icônes purgé, Explorateur redémarré.
    ///
    /// Sorti de <c>CmdApply</c> en même temps que la planification, et
    /// pour une raison que l'installateur a illustrée aussitôt : sa
    /// première version remplaçait ce rappel par ses propres lignes au
    /// lieu de l'y ajouter. Le registre était juste et rien ne changeait
    /// à l'écran, parce que personne n'avait prévenu Windows.
    /// </summary>
    internal static void Notifier(ThemeDefinition theme, Journal journal)
    {
        foreach (var m in Modules.Where(m => m.AppliesTo(theme)))
        {
            try { m.PostApply(theme, journal); }
            catch (Exception ex) { journal.Warn($"{m.Name} : {ex.Message}"); }
        }
    }

    /// <summary>
    /// Ce que les modules écriraient pour ce thème. Aucune écriture.
    ///
    /// Sorti de <c>CmdApply</c> pour l'installateur, qui compose un thème
    /// selon les pièces choisies et le fait appliquer par le même chemin.
    /// Dupliquer cette boucle aurait fait diverger les deux : une règle
    /// ajoutée ici — l'écartement des modules de niveau 2 sans élévation,
    /// par exemple — aurait manqué à l'autre.
    /// </summary>
    internal static List<PlanItem> Planifier(ThemeDefinition theme, Journal journal)
    {
        var planned = new List<PlanItem>();

        foreach (var m in Modules)
        {
            if (!m.AppliesTo(theme))
            {
                journal.Info($"module {m.Name} : non concerné par ce thème");
                continue;
            }

            // Un module de niveau 2 écrit dans HKLM. Sans élévation il
            // échouerait au milieu de l'application ; mieux vaut l'écarter
            // dès la planification et le dire.
            if (m.Level >= 2 && !Elevation.CanWriteHklm())
            {
                journal.Warn($"module {m.Name} : ignoré, droits administrateur requis");
                continue;
            }

            foreach (var c in m.Plan(theme))
                planned.Add(new PlanItem(m.Name, m.Level, c));
        }

        return planned;
    }

    // -------------------------------------------------------- refresh-icons

    private static int CmdRefreshIcons(string[] args)
    {
        bool complet = Has(args, "--purge");

        using var journal = new Journal("refresh-icons");

        journal.Step("Rafraîchissement du cache d'icônes");
        journal.Info("Les icônes sont référencées par chemin : remplacer un .ico sans");
        journal.Info("changer son nom ne modifie aucune valeur, et Windows continue");
        journal.Info("d'afficher l'ancienne image depuis son cache.");
        journal.Blank();

        if (complet)
        {
            journal.Warn("Purge complète : toutes les fenêtres de l'Explorateur vont se fermer.");
            journal.Blank();
            IconCache.PurgerEtRedemarrer(journal);
        }
        else
        {
            IconCache.Rafraichir(journal);
            journal.Blank();
            journal.Info("Si l'ancienne icône persiste, la purge complète est plus sûre :");
            journal.Info("  kurogane refresh-icons --purge");
        }

        journal.Blank();
        journal.Info($"Journal : {journal.Path}");
        return 0;
    }

    // ---------------------------------------------------------- probe-icons

    private static int CmdProbe(string[] args)
    {
        bool commit = Has(args, "--commit");

        using var journal = new Journal(commit ? "probe-icons" : "probe-simulation");

        journal.Step("Sonde de substitution d'icônes");

        string icon = IconProbe.EnsureWitnessIcon();
        journal.Info($"icône témoin : {icon}");
        journal.Info("Magenta barré de blanc : aucune icône de Windows ne lui ressemble,");
        journal.Info("donc aucun doute possible sur ce qui a été substitué.");

        bool hklm = IconProbe.CanWriteHklm();
        if (!hklm)
        {
            journal.Blank();
            journal.Warn("Pas de droits administrateur : les cibles de niveau 2 sont ignorées");
            journal.Warn("(dossiers, lecteurs, flèche de raccourci).");
            journal.Warn("Relancer dans un terminal élevé pour les inclure.");
        }

        var planned = IconProbe.Targets(icon, hklm)
                               .Select(t => new PlanItem(t.Group, t.Level, t.Change))
                               .ToList();

        if (planned.Count == 0)
        {
            journal.Warn("Aucune cible candidate.");
            return 0;
        }

        return Execute("Sonde d'icônes", planned, commit, journal, j =>
        {
            Native.NativeMethods.RefreshShellIcons();
            Native.NativeMethods.BroadcastThemeChange();
            j.Ok("Cache d'icônes du shell invalidé");
            j.Blank();
            j.Info("Redémarre explorer.exe, puis regarde : Bureau, volet de navigation");
            j.Info("de l'Explorateur, Ce PC, Corbeille (vide et pleine), un fichier .txt,");
            j.Info("et la flèche sur un raccourci.");
            j.Info("Tout ce qui N'EST PAS devenu magenta n'est pas substituable ici.");
        });
    }

    // ------------------------------------------------- probe-ownership (N3)

    private const string DrapeauPossession = "--autoriser-prise-de-possession";

    private static int CmdProbeOwnership(string[] args)
    {
        bool commit   = Has(args, "--commit");
        bool autorise = Has(args, DrapeauPossession);

        using var journal = new Journal(commit ? "probe-ownership" : "probe-ownership-simulation");

        journal.Step("SONDE DE NIVEAU 3 — PRISE DE POSSESSION DE CLÉS SYSTÈME");
        journal.Blank();
        journal.Warn("Cette opération modifie la SÉCURITÉ du système, pas son apparence.");
        journal.Warn("Elle attribue au groupe Administrateurs la propriété de clés");
        journal.Warn("détenues par SYSTEM et protégées en écriture.");
        journal.Blank();
        journal.Warn("OUTIL DE DIAGNOSTIC. L'enquête du 31/10/2026 a conclu que cette");
        journal.Warn("voie ne change RIEN aux icônes de l'Accès rapide. Aucun module de");
        journal.Warn("thème ne l'utilise, et elle n'a pas vocation à être livrée.");
        journal.Blank();
        journal.Info("Le descripteur de sécurité d'origine est capturé en entier et");
        journal.Info("restituable par restore. Mais une mise à jour cumulative de Windows");
        journal.Info("peut réécrire ces clés et réinitialiser leurs permissions.");
        journal.Blank();
        journal.Info("À n'exécuter que sur une machine de test disposant d'un point de");
        journal.Info("contrôle.");
        journal.Blank();

        if (!autorise)
        {
            journal.Error($"Autorisation absente. Ajouter {DrapeauPossession} pour continuer.");
            journal.Info($"Journal : {journal.Path}");
            return 2;
        }

        if (!Elevation.CanWriteHklm())
        {
            journal.Error("Session non élevée : terminal administrateur requis.");
            journal.Info($"Journal : {journal.Path}");
            return 2;
        }

        // Les privilèges sont vérifiés AVANT toute écriture : sans de quoi
        // rendre la propriété, on ne la prend pas.
        try { Privileges.EnablePourPriseDePossession(); }
        catch (Exception ex)
        {
            journal.Error(ex.Message);
            journal.Info($"Journal : {journal.Path}");
            return 1;
        }
        journal.Ok("Privilèges de prise et de restitution actifs");

        string icon = IconProbe.EnsureWitnessIcon();
        journal.Info($"icône témoin : {icon}");

        var planned = OwnershipProbe.Targets(icon)
                                    .Select(t => new PlanItem(t.Group, t.Level, t.Change))
                                    .ToList();

        if (planned.Count == 0)
        {
            journal.Warn("Aucune clé candidate présente sur ce système.");
            return 0;
        }

        return Execute("Sonde niveau 3", planned, commit, journal, j =>
        {
            Native.NativeMethods.RefreshShellIcons();
            Native.NativeMethods.BroadcastThemeChange();
            j.Ok("Cache d'icônes du shell invalidé");
            j.Blank();
            j.Info("Redémarre explorer.exe et regarde l'Accueil et le volet épinglé.");
            j.Info("Le groupe qui aura agi — classes ou folderdesc — désigne la");
            j.Info("famille de clés à retenir. L'autre sera abandonnée.");
            j.Blank();
            j.Warn("Rendre la propriété : kurogane restore --last --commit");
        });
    }

    // ------------------------------------------------------------ probe-mun

    /// <summary>
    /// Catalogue les icônes des binaires du shell. Lecture seule de bout en
    /// bout : pas de --commit, pas de point de restauration, rien à défaire.
    /// </summary>
    private static int CmdProbeMun(string[] args)
    {
        using var journal = new Journal("probe-mun");
        return MunProbe.Executer(journal, Flag(args, "--binaire"));
    }

    // --------------------------------------------------------- probe-taskbar

    private static int CmdProbeTaskbar()
    {
        using var journal = new Journal("probe-taskbar");
        return TaskbarProbe.Executer(journal);
    }

    private static int CmdProbeTaskbarFenetres()
    {
        using var journal = new Journal("probe-taskbar-fenetres");
        return TaskbarWindowProbe.Executer(journal);
    }

    /// <summary>
    /// Barre des tâches Kurogane. Masque celle de Windows le temps qu'elle
    /// tourne, et la rend en partant. Rien n'est écrit.
    /// </summary>
    private static int CmdInstaller(string[] args)
    {
        string? chemin = Flag(args, "--theme");

        if (chemin is null)
        {
            Console.Error.WriteLine(
                "Usage : kurogane installer --theme <fichier.json> [--tout] [--commit]");
            return 2;
        }

        // La fenêtre quand c'est l'exécutable fenêtré qui tourne, ou
        // quand on la demande. Deviner d'après la présence d'une console
        // serait fragile : une console existe parfois sans personne
        // devant.
        bool fenetre = Has(args, "--fenetre")
            || string.Equals(
                Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? ""),
                "kuroganew", StringComparison.OrdinalIgnoreCase);

        if (fenetre)
        {
            var application = new System.Windows.Application
            {
                ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose,
            };

            return application.Run(
                new Kurogane.Installation.FenetreInstallateur(chemin));
        }

        bool commit = Has(args, "--commit");

        using var journal = new Journal(commit ? "installer" : "installer-simulation");

        return Kurogane.Installation.Installateur.Installer(
            journal, chemin, commit, Has(args, "--tout"));
    }

    private static int CmdDesinstaller(string[] args)
    {
        bool commit = Has(args, "--commit");

        using var journal = new Journal(commit ? "desinstaller" : "desinstaller-simulation");

        return Kurogane.Installation.Installateur.Desinstaller(journal, commit);
    }

    private static int CmdBureau(string[] args)
    {
        if (args.Contains("--reveiller"))
        {
            using var sortie = new Journal("bureau-reveil");
            return Kurogane.Bureau.BureauApp.Reveiller(sortie);
        }

        string? chemin = Flag(args, "--theme");

        if (chemin is null)
        {
            Console.Error.WriteLine("Usage : kurogane bureau --theme <fichier.json> [--tracer]");
            Console.Error.WriteLine("        kurogane bureau --reveiller");
            return 2;
        }

        using var journal = new Journal("bureau");

        return Kurogane.Bureau.BureauApp.Executer(journal, ThemeDefinition.Load(chemin),
                                                  Has(args, "--tracer"));
    }

    private static int CmdBarre(string[] args)
    {
        string? chemin = Flag(args, "--theme");

        if (chemin is null)
        {
            Console.Error.WriteLine("Usage : kurogane barre --theme <fichier.json>");
            return 2;
        }

        using var journal = new Journal("barre");
        return Kurogane.Barre.BarreApp.Executer(journal, ThemeDefinition.Load(chemin));
    }

    /// <summary>
    /// Sonde l'habillage des fenêtres : pose les attributs DWM, rapporte ce
    /// que DWM répond pour chaque attribut de chaque fenêtre, attend, puis
    /// rend tout.
    ///
    /// Elle existe parce qu'un écran ne dit pas si un attribut a été refusé
    /// ou simplement ignoré par l'application. Le code de retour, lui, le
    /// dit. Rien n'est écrit : à la sortie, les fenêtres retrouvent
    /// l'habillage de Windows.
    /// </summary>
    private static int CmdProbeChrome(string[] args)
    {
        string? chemin = Flag(args, "--theme");

        if (chemin is null)
        {
            Console.Error.WriteLine("Usage : kurogane probe-chrome --theme <fichier.json> "
                                  + "[--secondes N]");
            return 2;
        }

        using var journal = new Journal("probe-chrome");

        var theme = ThemeDefinition.Load(chemin);
        journal.Info($"thème « {theme.Name} » v{theme.Version}");

        var f = theme.Fenetres;
        if (f is null)
        {
            journal.Error("ce thème ne déclare pas de section « fenetres ».");
            return 1;
        }

        var reglage = new Kurogane.Barre.ChromeFenetres.Reglage(
            CoinsCarres: f.CoinsCarres ?? false,
            BarreTitre:  f.BarreTitre is null ? null : ColorUtil.Parse(f.BarreTitre),
            TexteTitre:  f.TexteTitre is null ? null : ColorUtil.Parse(f.TexteTitre),
            Bordure:     f.Bordure    is null ? null : ColorUtil.Parse(f.Bordure));

        journal.Info($"coins carrés : {reglage.CoinsCarres}");
        journal.Info($"barre-titre  : {reglage.BarreTitre?.ToString() ?? "—"}");
        journal.Info($"texte-titre  : {reglage.TexteTitre?.ToString() ?? "—"}");
        journal.Info($"bordure      : {reglage.Bordure?.ToString() ?? "—"}");
        journal.Blank();

        // Mesure avant : sans elle, une couleur sombre posée sur le gris
        // sombre de Windows ne se distingue pas à l'œil, et on conclut à
        // tort que l'attribut n'a pas pris.
        var candidates = Kurogane.Barre.ChromeFenetres.Candidates();
        var avant = candidates.ToDictionary(
            c => c.Hwnd, c => Kurogane.Barre.MesureChrome.Lire(c.Hwnd));

        journal.Step("Pose");

        var chrome = new Kurogane.Barre.ChromeFenetres(reglage);
        int posees = chrome.Appliquer(journal);

        journal.Blank();
        journal.Ok($"{posees} fenêtre(s) traitée(s)");

        // DWM repeint de façon asynchrone : mesurer trop tôt lit l'ancienne
        // image.
        System.Threading.Thread.Sleep(700);

        journal.Blank();
        journal.Step("Mesure à l'écran");
        journal.Info("couleur dominante lue sur le pixel, avant → après");
        journal.Info("une fenêtre recouverte par une autre renvoie celle de devant");
        journal.Blank();

        foreach (var c in candidates)
        {
            var apres = Kurogane.Barre.MesureChrome.Lire(c.Hwnd);

            journal.Info($"  {c.Classe,-24} « {c.Titre} »");
            journal.Info($"      caption   {Couleur(avant.GetValueOrDefault(c.Hwnd)?.Caption)}"
                       + $" → {Couleur(apres?.Caption)}");
            journal.Info($"      bordure   {Couleur(avant.GetValueOrDefault(c.Hwnd)?.Bordure)}"
                       + $" → {Couleur(apres?.Bordure)}");
        }

        int secondes = int.TryParse(Flag(args, "--secondes"), out var n) ? n : 20;

        journal.Blank();
        journal.Step($"Observation — {secondes} s");
        journal.Info("Regarde les fenêtres maintenant. Entrée pour rendre avant la fin.");

        var fin = DateTime.UtcNow.AddSeconds(secondes);
        while (DateTime.UtcNow < fin)
        {
            // KeyAvailable lève si l'entrée est redirigée — cas d'un appel
            // depuis un script. On se contente alors d'attendre.
            if (!Console.IsInputRedirected
                && Console.KeyAvailable
                && Console.ReadKey(true).Key == ConsoleKey.Enter) break;
            System.Threading.Thread.Sleep(100);
        }

        journal.Blank();
        journal.Step("Restitution");
        chrome.Restaurer();
        journal.Ok("Habillage rendu à Windows.");
        journal.Info("Rien n'a été écrit : il n'y a aucun état à restaurer.");

        return 0;
    }

    private static string Couleur(Rgb? c) => c?.ToString() ?? "—";

    /// <summary>
    /// Sonde la faisabilité du remplacement de l'Explorateur comme
    /// gestionnaire de dossiers. Lecture seule.
    /// </summary>
    private static int CmdProbeExplorateur(string[] args)
    {
        using var journal = new Journal("probe-explorateur");

        if (args.Contains("--espace")) return ExplorateurProbe.Espace(journal);

        if (args.Contains("--presse-papiers"))
            return ExplorateurProbe.PressePapiers(journal);

        if (args.Contains("--reseau")) return ReseauProbe.Executer(journal);

        bool commit = args.Contains("--commit");

        if (args.Contains("--ouverture"))
            return ExplorateurProbe.Ouverture(journal, commit);

        if (args.Contains("--essai"))
            return ExplorateurProbe.Essai(journal, commit);

        return ExplorateurProbe.Executer(journal);
    }

    /// <summary>
    /// Produit et applique le thème de contraste décrit par le fichier de
    /// thème. Hors du socle de registre, et c'est assumé : un thème possède
    /// une annulation native que Windows expose à l'utilisateur. La
    /// simulation reste le défaut.
    /// </summary>
    private static int CmdContraste(string[] args)
    {
        using var journal = new Journal("contraste");

        bool commit = args.Contains("--commit");

        if (args.Contains("--retirer"))
        {
            journal.Step("Retrait");

            if (!commit)
            {
                journal.Info("Simulation : le thème sombre de Windows serait appliqué.");
                journal.Info("Ajouter --commit pour le faire.");
                return 0;
            }

            ContrasteTheme.Retirer();
            journal.Ok("Thème sombre de Windows appliqué.");
            journal.Blank();
            journal.Info("L'accent et le fond d'écran de Kurogane sont à reposer :");
            journal.Info("  kurogane apply --theme <fichier.json> --commit");
            return 0;
        }

        string? chemin = Flag(args, "--theme");

        if (chemin is null)
        {
            Console.Error.WriteLine("Usage : kurogane contraste --theme <fichier.json> "
                                  + "[--commit]");
            Console.Error.WriteLine("        kurogane contraste --retirer [--commit]");
            return 2;
        }

        var theme = ThemeDefinition.Load(chemin);
        journal.Info($"thème « {theme.Name} » v{theme.Version}");

        if (theme.Contraste is null)
            journal.Warn("ce thème ne déclare pas de section « contraste » : "
                       + "la palette par défaut s'applique");

        journal.Blank();

        string contenu = ContrasteTheme.Generer(theme);
        string cible   = ContrasteTheme.Destination(theme);

        journal.Step("Fichier produit");
        journal.Info($"destination : {cible}");
        journal.Blank();

        foreach (var ligne in contenu.Split('\n'))
            journal.Info("  " + ligne.TrimEnd('\r'));

        journal.Blank();

        if (!commit)
        {
            journal.Step("Simulation");
            journal.Info("Rien n'a été écrit. Ajouter --commit pour écrire et appliquer.");
            return 0;
        }

        journal.Step("Application");
        ContrasteTheme.Ecrire(cible, contenu);
        journal.Ok($"écrit : {cible}");

        ContrasteTheme.Lancer(cible);
        journal.Ok("thème lancé — les Paramètres s'ouvrent et l'appliquent");

        journal.Blank();
        journal.Info("Les .theme livrés par Windows ne sont pas touchés.");
        journal.Info("Retrait : Paramètres > Accessibilité > Thèmes contrastés > Aucun,");
        journal.Info("ou : kurogane contraste --retirer --commit");
        journal.Blank();
        journal.Warn("L'accent et le mode sombre des applications sont écrasés par");
        journal.Warn("le moteur de thèmes. Les reposer : kurogane apply --commit");

        return 0;
    }

    /// <summary>
    /// Relève l'état des clés qu'un thème de contraste peut modifier, ou le
    /// compare à un relevé antérieur. Lecture seule du registre : le seul
    /// fichier écrit est le relevé lui-même, dans le dossier courant.
    /// </summary>
    private static int CmdProbeContraste(string[] args)
    {
        using var journal = new Journal("probe-contraste");
        return ContrasteProbe.Executer(journal,
            Flag(args, "--sortie"), Flag(args, "--comparer"));
    }

    /// <summary>
    /// Confronte le pack d'icônes à ce que le projet référence.
    /// </summary>
    private static int CmdProbePack(string[] args)
    {
        string? chemin = Flag(args, "--theme");

        if (chemin is null)
        {
            Console.Error.WriteLine("Usage : kurogane probe-pack --theme <fichier.json>");
            return 2;
        }

        using var journal = new Journal("probe-pack");
        return PackProbe.Executer(journal, ThemeDefinition.Load(chemin));
    }

    private static int CmdProbeBureau(string[] args)
    {
        using var journal = new Journal("probe-bureau");

        return args.Contains("--menu")
            ? Probe.BureauProbe.Menu(journal)
            : Probe.BureauProbe.Executer(journal, args.Contains("--essai"));
    }

    /// <summary>
    /// Premier argument qui n'est ni une option, ni la valeur d'une option.
    /// </summary>
    private static string? Positionnel(string[] args)
    {
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i].StartsWith('-')) continue;

            // Précédé d'une option : c'est sa valeur, pas un argument libre.
            if (i > 1 && args[i - 1].StartsWith('-')) continue;

            return args[i];
        }

        return null;
    }

    /// <summary>
    /// Ouvre l'explorateur Kurogane. Le thème est facultatif : sans lui, la
    /// fenêtre s'ouvre sans icônes plutôt que de refuser de démarrer.
    /// </summary>
    /// <summary>
    /// Désigne Kurogane comme ouvreur de dossiers, par le socle.
    ///
    /// Commande à part et non réglage de thème : changer ce qui s'ouvre au
    /// double-clic n'est pas de la mise en couleurs, et ne doit pas
    /// arriver par surprise au détour d'un « apply ». Le module reste
    /// néanmoins dans la liste, pour un thème qui le demanderait
    /// explicitement.
    /// </summary>
    private static int CmdExplorateurDefaut(string[] args)
    {
        string? chemin = Flag(args, "--theme");

        if (chemin is null)
        {
            Console.Error.WriteLine(
                "Usage : kurogane explorateur --defaut --theme <fichier.json> [--commit]");
            return 2;
        }

        bool commit = Has(args, "--commit");

        using var journal = new Journal(commit ? "explorateur-defaut" : "simulation");

        var theme = ThemeDefinition.Load(chemin);

        journal.Step("Kurogane comme ouvreur de dossiers");
        journal.Info($"thème : {Path.GetFullPath(chemin)}");
        journal.Info($"exécutable : {Environment.ProcessPath}");
        journal.Blank();

        var module = new ExplorateurDefautModule();

        // AppliesTo lit le thème ; ici c'est la commande qui décide, pas
        // le fichier. On planifie directement.
        var planned = module.Plan(theme)
                            .Select(c => new PlanItem(module.Name, module.Level, c))
                            .ToList();

        return Execute(theme.Name, planned, commit, journal,
                       j => module.PostApply(theme, j));
    }

    private static int CmdExplorateur(string[] args)
    {
        using var journal = new Journal("explorateur");

        ThemeDefinition? theme = null;

        if (Flag(args, "--theme") is { } chemin)
            theme = ThemeDefinition.Load(chemin);

        // Le premier argument libre sert de dossier de départ : c'est la
        // forme qu'aura l'appel du shell quand l'explorateur deviendra le
        // gestionnaire par défaut.
        //
        // « Libre » veut dire qui ne suit pas une option : sans cette
        // précaution, la valeur de --theme serait prise pour un dossier.
        string? depart = Flag(args, "--chemin") ?? Positionnel(args);

        return Kurogane.Explorateur.ExplorateurApp.Executer(journal, theme, depart);
    }

    // --------------------------------------------- probe-mun-ecriture (A)

    /// <summary>
    /// Valide le graveur de ressources sur une COPIE du binaire système.
    /// Pas de --commit : cette commande n'écrit que dans notre dossier, et
    /// Windows continue d'utiliser son propre fichier.
    /// </summary>
    private static int CmdProbeMunEcriture(string[] args)
    {
        string? brut = Flag(args, "--ressource");

        if (brut is not null && !int.TryParse(brut, out _))
        {
            Console.Error.WriteLine($"--ressource attend un nombre, reçu « {brut} ».");
            return 2;
        }

        int ressource = brut is null ? 112 : int.Parse(brut);

        using var journal = new Journal("probe-mun-ecriture");
        return MunWriteProbe.Executer(journal, ressource);
    }

    // ------------------------------------------------- substitution (B)

    /// <summary>
    /// Les cinq dossiers du profil que le registre ne sait pas atteindre.
    /// Le Bureau (183) n'y figure pas : il passe déjà par HKCU.
    /// </summary>
    private static readonly int[] AccesRapide = { 112, 113, 108, 184, 189 };

    private static int CmdSubstituerMun(string[] args)
    {
        if (!TryRessources(args, out var ressources)) return 2;

        using var journal = new Journal("substituer-mun");
        return MunSubstitution.Appliquer(journal, ressources,
            theme:    Flag(args, "--theme"),
            commit:   Has(args, "--commit"),
            autorise: Has(args, "--autoriser-fichier-systeme"));
    }

    private static int CmdRestaurerMun(string[] args)
    {
        using var journal = new Journal("restaurer-mun");
        return MunSubstitution.Restaurer(journal, Has(args, "--commit"));
    }

    private static int CmdEtatMun()
    {
        using var journal = new Journal("etat-mun");
        return MunSubstitution.Etat(journal);
    }

    private static bool TryRessources(string[] args, out int[] ressources)
    {
        ressources = AccesRapide;

        string? brut = Flag(args, "--ressources");
        if (brut is null) return true;

        var morceaux = brut.Split(',', StringSplitOptions.RemoveEmptyEntries
                                     | StringSplitOptions.TrimEntries);
        var liste = new List<int>(morceaux.Length);

        foreach (var m in morceaux)
        {
            if (!int.TryParse(m, out int n))
            {
                Console.Error.WriteLine($"--ressources : « {m} » n'est pas un nombre.");
                return false;
            }
            liste.Add(n);
        }

        if (liste.Count == 0)
        {
            Console.Error.WriteLine("--ressources : liste vide.");
            return false;
        }

        ressources = liste.ToArray();
        return true;
    }

    // ------------------------------------------------------------- exécution

    internal sealed record PlanItem(string Group, int Level, IChange Change);

    /// <summary>
    /// Chemin commun à toute commande qui écrit : capture de l'état d'origine,
    /// écartement des valeurs déjà conformes, point de restauration posé AVANT
    /// la première écriture, application avec retour arrière automatique.
    ///
    /// Aucune commande ne doit réimplémenter cette séquence — c'est elle qui
    /// porte les garanties du projet, et une deuxième copie finirait par
    /// diverger de celle-ci.
    /// </summary>
    internal static int Execute(string planName, List<PlanItem> planned, bool commit,
                                Journal journal, Action<Journal>? notify)
    {
        var pending = new List<(PlanItem Item, ChangeRecord Record)>();
        int conformes = 0;

        foreach (var item in planned)
        {
            var rec = item.Change.Capture();
            if (rec.IsNoOp) { conformes++; continue; }
            pending.Add((item, rec));
        }

        journal.Blank();
        journal.Step($"Plan : {pending.Count} modification(s)"
                   + (conformes > 0 ? $", {conformes} valeur(s) déjà conforme(s)" : ""));
        journal.Blank();

        if (pending.Count == 0)
        {
            journal.Ok("Le système est déjà dans l'état visé.");
            journal.Blank();
            journal.Info("Si tu viens de remplacer des fichiers d'icônes, c'est normal :");
            journal.Info("le registre stocke leur chemin, pas leur contenu. Rien n'a changé");
            journal.Info("pour l'outil, mais Windows affiche encore son cache.");
            journal.Info("  kurogane refresh-icons --purge");
            journal.Info($"Journal : {journal.Path}");
            return 0;
        }

        string? currentGroup = null;
        foreach (var (item, rec) in pending)
        {
            if (item.Group != currentGroup)
            {
                currentGroup = item.Group;
                journal.Info($"[{item.Group}] niveau {item.Level}");
            }
            journal.Info($"  - {rec.Description}");
            journal.Info($"    {rec.Render()}");
        }

        var records = pending.Select(p => p.Record).ToList();
        journal.Blank();

        // Contrôle d'écriture AVANT toute modification. L'élévation ne dit pas
        // tout : la permission se joue clé par clé, et certaines appartiennent
        // à TrustedInstaller. Échouer ici coûte zéro écriture ; échouer au
        // milieu du plan coûte un retour arrière.
        var refusees = pending.Where(p => !p.Item.Change.DeferWriteCheck
                                       && !p.Item.Change.CanWrite()).ToList();
        if (refusees.Count > 0)
        {
            journal.Error($"{refusees.Count} cible(s) refusent l'écriture :");
            foreach (var (_, rec) in refusees)
                journal.Error($"  {rec.Target}");
            journal.Blank();
            journal.Info("Ces clés appartiennent généralement à TrustedInstaller :");
            journal.Info("y écrire imposerait d'en prendre possession, ce que ce projet");
            journal.Info("s'interdit. Rien n'a été écrit.");
            journal.Info($"Journal : {journal.Path}");
            return 1;
        }

        if (!commit)
        {
            journal.Step("SIMULATION — rien n'a été écrit.");
            journal.Info("Relancer avec --commit pour appliquer.");
            journal.Blank();
            journal.Info($"Journal : {journal.Path}");
            return 0;
        }

        // Point de restauration AVANT toute écriture.
        var snapshot = Snapshot.Create(planName, records);
        string snapPath = snapshot.Save();
        journal.Step($"Point de restauration : {snapPath}");
        journal.Blank();

        int applied = 0;
        try
        {
            foreach (var (item, _) in pending)
            {
                item.Change.Apply();
                applied++;
            }
            journal.Ok($"{applied} modification(s) appliquée(s)");
        }
        catch (Exception ex)
        {
            // Nommer la cible, pas seulement son rang : un numéro oblige à
            // recompter le plan à la main pour savoir ce qui a échoué.
            var fautive = applied < pending.Count ? pending[applied].Item : null;

            journal.Error($"Échec à la modification {applied + 1} sur {pending.Count}");

            if (fautive is not null)
            {
                journal.Error($"  module      : {fautive.Group} (niveau {fautive.Level})");
                journal.Error($"  cible       : {fautive.Change.Target}");
                journal.Error($"  description : {fautive.Change.Description}");
            }

            journal.Error($"  {ex.GetType().Name} : {ex.Message}");

            if (ex is UnauthorizedAccessException && fautive is not null
                && fautive.Change.Target.StartsWith("HKCU", StringComparison.Ordinal))
            {
                journal.Blank();
                journal.Info("Un refus de droits sur HKCU est inhabituel : la ruche");
                journal.Info("appartient à l'utilisateur. Certaines valeurs sont");
                journal.Info("interceptées au niveau du noyau par le User Choice");
                journal.Info("Protection Driver (ucpd.sys), que Microsoft a introduit");
                journal.Info("en 2024. Aucune élévation ne contourne ce blocage.");
                journal.Info("Retire le réglage concerné du fichier de thème.");
            }
            journal.Step("Retour arrière automatique");

            for (int i = applied - 1; i >= 0; i--)
            {
                try { Changes.Revert(records[i]); }
                catch (Exception rex) { journal.Error($"  {records[i].Target} : {rex.Message}"); }
            }

            journal.Info($"État d'origine rétabli. Point de restauration conservé : {snapPath}");
            journal.Info($"Journal : {journal.Path}");
            return 1;
        }

        if (notify is not null)
        {
            journal.Blank();
            journal.Step("Notification du système");
            notify(journal);
        }

        journal.Blank();
        journal.Step("Terminé.");
        journal.Info("Annuler : kurogane restore --last --commit");
        journal.Info($"Journal : {journal.Path}");
        return 0;
    }

    // -------------------------------------------------------------- restore

    private static int CmdRestore(string[] args)
    {
        bool commit = Has(args, "--commit");
        string? explicitPath = Flag(args, "--snapshot");

        (string Path, Snapshot Snap)? target = explicitPath is not null
            ? (explicitPath, Snapshot.Load(explicitPath))
            : Snapshot.Latest();

        if (target is null)
        {
            Console.Error.WriteLine("Aucun point de restauration disponible.");
            return 2;
        }

        using var journal = new Journal(commit ? "restore" : "restore-simulation");

        var (path, snap) = target.Value;
        journal.Step($"Point de restauration {snap.Id}");
        journal.Info($"thème appliqué   : {snap.ThemeName}");
        journal.Info($"créé le          : {snap.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}");
        journal.Info($"modifications    : {snap.Changes.Count}");
        journal.Info($"fichier          : {path}");
        journal.Blank();

        foreach (var r in snap.Changes)
            journal.Info($"  - {r.Target} -> {(r.Existed ? "valeur d'origine" : "suppression (n'existait pas)")}");

        journal.Blank();

        if (!commit)
        {
            journal.Step("SIMULATION — rien n'a été restauré.");
            journal.Info("Relancer avec --commit pour restaurer.");
            journal.Info($"Journal : {journal.Path}");
            return 0;
        }

        int ok = 0, failed = 0;
        foreach (var r in Enumerable.Reverse(snap.Changes))
        {
            try { Changes.Revert(r); ok++; }
            catch (Exception ex) { failed++; journal.Error($"{r.Target} : {ex.Message}"); }
        }

        Native.NativeMethods.BroadcastThemeChange();
        Native.NativeMethods.RefreshShellIcons();

        journal.Blank();
        journal.Step($"Restauré : {ok} / {snap.Changes.Count}" + (failed > 0 ? $"  ({failed} en échec)" : ""));
        journal.Info($"Journal : {journal.Path}");
        return failed > 0 ? 1 : 0;
    }

    // ----------------------------------------------------------------- list

    private static int CmdList()
    {
        var all = Snapshot.ListAll();
        if (all.Count == 0)
        {
            Console.WriteLine("Aucun point de restauration.");
            Console.WriteLine($"(dossier : {Snapshot.SnapshotDirectory})");
            return 0;
        }

        Console.WriteLine($"{"ID",-18} {"DATE",-20} {"MODIFS",-7} THÈME");
        foreach (var (_, s) in all)
            Console.WriteLine($"{s.Id,-18} {s.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}  "
                            + $"{s.Changes.Count,-7} {s.ThemeName}");

        Console.WriteLine();
        Console.WriteLine($"Dossier : {Snapshot.SnapshotDirectory}");
        return 0;
    }

    // ---------------------------------------------------------------- utils

    private static bool Has(string[] args, string flag) =>
        args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    private static string? Flag(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }

    private static bool IsHelp(string a) =>
        a is "-h" or "--help" or "/?" or "help";

    private static int Unknown(string cmd)
    {
        Console.Error.WriteLine($"Commande inconnue : {cmd}");
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine($"""
            kurogane {Version} — personnalisation réversible de Windows 11

            COMMANDES
              apply --theme <fichier.json> [--commit]
                  Simule l'application du thème. Sans --commit, rien n'est écrit.

              restore [--snapshot <fichier.json> | --last] [--commit]
                  Simule la restauration. Sans --commit, rien n'est écrit.
                  Par défaut, reprend le point de restauration le plus récent.

              list
                  Liste les points de restauration.

              refresh-icons [--purge]
                  Force Windows à relire les fichiers d'icônes. Utile après
                  avoir remplacé un .ico sans changer son nom : l'outil n'a
                  alors rien à modifier, mais le cache du shell est périmé.
                  --purge ferme l'Explorateur et supprime ses bases de cache.

              contraste --theme <fichier.json> [--commit]
              contraste --retirer [--commit]
                  Produit le thème de contraste décrit par la section
                  « contraste » du fichier de thème, et l'applique. C'est la
                  seule voie documentée qui atteigne l'intérieur de
                  l'Explorateur de Windows 11 : ses couleurs sont lues par le
                  shell, par les contrôles Win32 et par WinUI.
                  Hors du socle de registre : un thème possède une annulation
                  native, que Windows expose dans les Paramètres. Les .theme
                  livrés par Windows ne sont pas touchés.
                  Sans --commit, le fichier est affiché, pas écrit.

              probe-pack --theme <fichier.json>
                  Confronte le pack d'icônes à ce que le thème, la barre et
                  la table des types de fichiers référencent. Signale les
                  noms demandés sans fichier, et les fichiers que rien ne
                  lit — c'est ce second cas qui est passé inaperçu deux jours
                  durant. Lecture seule.

              probe-bureau [--essai | --menu]
                  Relève la pile de fenêtres du bureau — Progman, WorkerW,
                  SHELLDLL_DefView, SysListView32 — et où la vue des icônes
                  se trouve réellement sur cette machine. Avec --essai, la
                  masque trois secondes puis la rétablit, pour savoir si une
                  couche Kurogane pourrait occuper le bureau. Rien n'est
                  écrit : ShowWindow ne laisse pas de trace.
                  --menu relève d'où viennent les entrées du menu du bureau :
                  le shell, la clé DesktopBackground\Shell, et les
                  gestionnaires COM. Lecture seule.

              probe-explorateur [--essai | --ouverture [--commit] | --espace
                                 | --presse-papiers | --reseau]
                  Relève qui ouvre un dossier aujourd'hui, où c'est écrit, et
                  si le User Choice Protection Driver intercepte les
                  associations. Décide si l'explorateur Kurogane pourra un
                  jour remplacer celui de Windows ou restera une application
                  lancée à la main. Lecture seule.
                  --essai écrit une surcharge utilisateur, la relit et la
                  défait, pour savoir si le pilote intercepte cette clé — son
                  état seul ne le dit pas. La valeur écrite reproduit le
                  comportement actuel de Windows : un nettoyage manqué ne
                  casserait rien. Sans --commit, rien n'est écrit.
                  --ouverture va plus loin : elle fait pointer la surcharge
                  sur Kurogane, attend que tu ouvres un dossier, et vérifie
                  que le shell a bien appelé notre commande. Une clé acceptée
                  n'est pas une clé lue. Le relais rouvre le dossier avec
                  l'Explorateur, donc une surcharge oubliée ne casse rien.

              probe-contraste [--sortie <fichier.json>]
                              [--comparer <fichier.json>]
                  Relève en entier les clés de registre qu'un thème de
                  contraste peut modifier, et les range dans un fichier.
                  Relancée avec --comparer, affiche l'écart avec un relevé
                  antérieur en distinguant les valeurs modifiées, créées et
                  supprimées — ce qui se défait par une réécriture de ce qui
                  se défait par une suppression.
                  Lecture seule du registre.

              probe-chrome --theme <fichier.json> [--secondes N]
                  Pose l'habillage des fenêtres et rapporte, pour chaque
                  fenêtre et chaque attribut, ce que DWM répond. Attend puis
                  rend tout. Sert à distinguer un attribut refusé par
                  Windows d'un attribut accepté mais ignoré par
                  l'application. Rien n'est écrit.

              explorateur --defaut --theme <fichier.json> [--commit]
                  Désigne Kurogane comme ouvreur de dossiers : un double-clic
                  sur un dossier ouvre l'explorateur Kurogane au lieu de
                  celui de Windows.
                  Trois clés en HKCU, sans élévation. Ce qui compte est la
                  DÉSIGNATION du verbe par défaut, pas son nom : Windows
                  déclare qu'un dossier n'en a pas, et définir un verbe
                  « open » sans le désigner ne déclenche rien.
                  Win+E reste à l'Explorateur, qui passe par une autre clé.
                  Passe par le socle : pour revenir en arrière,
                  « restore --last --commit ».
                  Sans --commit, rien n'est écrit.

              explorateur [<dossier>] [--theme <fichier.json>]
                  Ouvre l'explorateur Kurogane sur un dossier. Navigation en
                  lecture seule : listage, précédent, suivant, parent,
                  double-clic pour entrer dans un dossier ou ouvrir un
                  fichier avec son application.
                  Rien n'est créé, renommé ni supprimé. La barre d'état
                  affiche les temps de lecture et de rendu.

              installer --theme <fichier.json> [--tout] [--commit] [--fenetre]
                  Installe Kurogane dans %LOCALAPPDATA%\Kurogane et pose les
                  pieces choisies. Sans --tout, chaque piece est proposee :
                  apparence, icones du shell, explorateur par defaut,
                  lancement a l'ouverture de session.
                  Le registre stocke des chemins ABSOLUS vers les icones :
                  tant que l'outil tourne depuis son dossier de compilation,
                  c'est ce dossier qui est inscrit partout. L'installation
                  regle ca en posant le theme a cote des ressources.
                  Tout passe par le socle : restore --last --commit defait.

              desinstaller [--commit]
                  Retire Kurogane en un geste : arrete les pieces, defait
                  toutes les cles posees depuis le premier jour, supprime
                  les fichiers installes. Les journaux sont conserves.
                  L'ordre compte et c'est pourquoi c'est une commande :
                  la couche bureau reveille la vue de Windows en se
                  fermant, un executable en cours ne s'efface pas, et les
                  points de restauration vivent dans le dossier supprime.

              bureau --theme <fichier.json> [--tracer]
              bureau --reveiller
                  Occupe le bureau : la vue des icônes de Windows est
                  endormie et la couche Kurogane prend sa place, sous toutes
                  les fenêtres. Étape 1 — la couche n'affiche pas encore
                  d'icônes ; elles viendront du dossier Bureau.
                  Occupe le terminal jusqu'à Ctrl+C, qui rend le bureau de
                  Windows. Rien n'est écrit sur le disque : ShowWindow ne
                  laisse pas de trace, et un redémarrage de l'Explorateur
                  rend la vue de toute façon.
                  --reveiller rend la vue sans rien lancer, pour le cas où
                  un processus aurait été tué avant d'avoir pu se défendre.

              barre --theme <fichier.json>
                  Remplace la barre des tâches de Windows par celle de
                  Kurogane : la barre de Windows est masquée, la nôtre vient
                  se loger exactement dans la bande qu'elle réserve.
                  Si le thème déclare une section « fenetres », habille aussi
                  les barres de titre de toutes les applications : angles
                  vifs, couleurs de titre et de liseré. Les applications qui
                  dessinent leur propre barre de titre — Chrome, Firefox,
                  VS Code — restent inchangées.
                  Occupe le terminal jusqu'à Ctrl+C, qui rend la barre de
                  Windows et l'habillage. Rien n'est écrit sur le disque.

              probe-taskbar
                  Inventaire en lecture seule de la barre des tâches et du
                  menu Démarrer : ce qui existe sur cette version de Windows,
                  ce que ça vaut, et ce qui est absent. Rien n'est écrit.

              probe-mun [--binaire <nom ou chemin>]
                  Catalogue les icônes stockées dans imageres.dll.mun,
                  shell32.dll.mun et ddores.dll.mun. Extrait un .ico par
                  groupe et produit une planche de contact HTML indexée par
                  identifiant de ressource.
                  Lecture seule : aucun fichier système n'est ouvert en
                  écriture, aucune élévation n'est requise, il n'y a rien à
                  annuler.

              probe-mun-ecriture [--ressource <n>]
                  Étape A de la substitution de ressources. Copie
                  imageres.dll.mun dans notre dossier, y remplace un groupe
                  d'icônes par un témoin, puis relit la copie pour vérifier
                  que le groupe visé porte le témoin et que toutes les autres
                  ressources sont intactes, octet pour octet.
                  Par défaut, la ressource 112 (Documents).
                  Le fichier système n'est ouvert qu'en lecture, pour être
                  copié. La copie n'est pas installée.

              substituer-mun [--theme <fichier.json>] [--ressources 112,113,…]
                             [--commit] [--autoriser-fichier-systeme]
                  Remplace des groupes d'icônes dans imageres.dll.mun, le
                  fichier système où le shell puise ses icônes. Par défaut,
                  les cinq dossiers du profil que le registre n'atteint pas :
                  Documents, Images, Musique, Téléchargements, Vidéos.
                  Avec --theme, les images viennent des .ico du thème ; sans,
                  un témoin magenta est gravé — c'est le mode diagnostic.
                  Le candidat est construit en mémoire et subit le contrôle
                  d'intégrité complet AVANT que le système soit touché.
                  Droits administrateur, double autorisation, redémarrage
                  nécessaire. Aucun module de thème ne l'appelle.

              restaurer-mun [--commit]
                  Remet le fichier d'origine. Refuse si Windows a remplacé le
                  fichier depuis : réinstaller un binaire périmé annulerait
                  un correctif de sécurité.

              etat-mun
                  Indique si une substitution est en place, et si le fichier
                  installé est toujours celui de Kurogane.

              probe-icons [--commit]
                  Écrit une icône témoin dans toutes les cibles de
                  substitution candidates, pour découvrir lesquelles cette
                  version de Windows accepte réellement. Un terminal
                  administrateur ajoute les cibles de niveau 2.
                  S'annule comme le reste : restore --last --commit.

            PRINCIPE
              La simulation est le mode par défaut : --commit est toujours
              nécessaire pour écrire. Chaque application enregistre l'état
              d'origine sur disque AVANT la première écriture, et un échec en
              cours de route déclenche un retour arrière automatique.

            EXEMPLE
              kurogane apply --theme themes\kurogane-obsidian.json
              kurogane apply --theme themes\kurogane-obsidian.json --commit
              kurogane probe-icons --commit
              kurogane restore --last --commit
            """);
    }
}
