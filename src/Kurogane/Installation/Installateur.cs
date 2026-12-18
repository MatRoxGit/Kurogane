using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kurogane.Core;
using Kurogane.Theme;

namespace Kurogane.Installation;

/// <summary>
/// Installe Kurogane dans un emplacement stable, et pose les pièces
/// choisies.
///
/// Le besoin ne vient pas du confort. Le registre et les
/// <c>desktop.ini</c> stockent des chemins ABSOLUS vers les icônes :
/// tant que l'outil tourne depuis son dossier de compilation, c'est ce
/// dossier qui est inscrit partout, et le déplacer casse tout en
/// silence. Le README portait ça comme une dette à régler avant tout
/// empaquetage.
///
/// La correction n'a rien demandé de particulier : un thème résout ses
/// chemins relatifs depuis SON dossier. Posé dans
/// <c>%LOCALAPPDATA%\Kurogane\themes\</c>, il écrit donc déjà les bons
/// chemins. Il suffisait de cesser de travailler depuis le dossier de
/// compilation.
///
/// Les pièces se choisissent. Une installation qui pose tout d'office
/// imposerait le bureau et la barre à qui ne voulait que les icônes, et
/// il n'y a aucune raison de lier ces décisions entre elles.
///
/// Rien ne sort du socle : l'installateur compose un thème selon les
/// choix, annule les sections écartées et fait appliquer le reste par le
/// même chemin que <c>apply</c>. Les écritures sont donc capturées et
/// <c>restore</c> les défait.
/// </summary>
internal static class Installateur
{
    /// <summary>
    /// Où Kurogane s'installe. <c>%LOCALAPPDATA%</c> et non
    /// <c>Program Files</c> : tout ce que l'outil écrit par défaut est en
    /// HKCU, pour l'utilisateur courant, sans élévation. S'installer à
    /// l'échelle de la machine demanderait des droits que le reste du
    /// projet se refuse.
    /// </summary>
    internal static string Racine => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Kurogane");

    /// <summary>
    /// Vrai si la destination porte déjà les ressources. Sert à savoir
    /// si une simulation peut raisonner sur les chemins installés.
    /// </summary>
    private static bool DestinationPrete =>
        Directory.Exists(Path.Combine(Racine, "assets"))
        && Directory.Exists(Path.Combine(Racine, "themes"));

    /// <summary>Une pièce proposée à l'installation.</summary>
    internal sealed record Piece(
        string Cle,
        string Titre,
        string Detail,
        Action<ThemeDefinition> Retirer);

    /// <summary>
    /// Ce qui peut être posé, et comment l'écarter.
    ///
    /// Écarter plutôt que sélectionner : les sections du thème sont
    /// nullables, et annuler une section suffit à rendre son module « non
    /// concerné ». Aucun mécanisme parallèle, aucune liste de modules à
    /// tenir à jour en double.
    /// </summary>
    internal static readonly Piece[] Pieces =
    {
        new("apparence", "Apparence du système",
            "mode sombre, couleur d'accent, fond d'écran, barre des tâches, menu Démarrer",
            t => { t.DarkMode = null; t.Accent = null; t.Wallpaper = null;
                   t.Taskbar = null; t.StartMenu = null; }),

        new("icones", "Icônes du shell",
            "Ce PC, corbeille, réseau, dossiers du profil",
            t => t.Icons = null),

        new("explorateur", "Explorateur Kurogane par défaut",
            "le double-clic sur un dossier, « Ce PC », la corbeille et le réseau",
            t => { if (t.Explorateur is { } e) e.Defaut = false; }),

        new("demarrage", "Barre et bureau à l'ouverture de session",
            "les deux se lancent automatiquement",
            t => t.Demarrage = null),
    };

    // ------------------------------------------------------- installation

    /// <summary>
    /// Pose l'installation.
    ///
    /// <paramref name="choix"/> nomme les pièces retenues. Null : la
    /// console les demande une par une. La fenêtre, elle, les connaît
    /// déjà — et c'est tout ce qui la distingue du terminal, le moteur
    /// étant le même.
    /// </summary>
    internal static int Installer(Journal journal, string theme, bool commit,
                                  bool tout,
                                  IReadOnlyCollection<string>? choix = null)
    {
        string source = Path.GetDirectoryName(Environment.ProcessPath ?? "") ?? "";

        if (source.Length == 0)
        {
            journal.Error("Impossible de déterminer le dossier courant.");
            return 1;
        }

        journal.Step("Installation de Kurogane");
        journal.Info($"depuis : {source}");
        journal.Info($"vers   : {Racine}");
        journal.Blank();

        if (string.Equals(source.TrimEnd('\\'), Racine.TrimEnd('\\'),
                          StringComparison.OrdinalIgnoreCase))
        {
            journal.Warn("L'outil tourne déjà depuis le dossier d'installation.");
            journal.Info("Les fichiers ne seront pas recopiés sur eux-mêmes.");
            journal.Blank();
        }

        var retenues = choix is not null
            ? Pieces.Where(p => choix.Contains(p.Cle)).ToList()
            : tout ? Pieces.ToList() : Choisir(journal);

        if (retenues.Count == 0)
        {
            journal.Warn("Aucune pièce retenue : seuls les fichiers seraient copiés.");
            journal.Blank();
        }

        // Les fichiers d'abord : le thème qu'on va appliquer est celui de
        // la destination, et ses chemins n'ont de sens qu'une fois posé.
        if (commit)
        {
            Arreter(journal);

            if (!Copier(journal, source)) return 1;
        }

        string installe = Path.Combine(Racine, "themes", Path.GetFileName(theme));

        var definition = Composer(journal, theme, installe, commit, retenues);
        if (definition is null) return 1;

        if (!commit && !DestinationPrete)
        {
            journal.Warn("Ce plan est INCOMPLET : première installation.");
            journal.Info("Les ressources sont cherchées dans le dossier source,");
            journal.Info("puisque la destination est encore vide. Les chemins");
            journal.Info("d'icônes calculés sont donc ceux de la source, et");
            journal.Info("comptent comme « déjà conformes ». Après la copie ils");
            journal.Info("viseront le dossier d'installation : l'application");
            journal.Info("réelle écrira plus de lignes que celles listées ici.");
            journal.Blank();
        }

        journal.Step($"Thème « {definition.Name} » v{definition.Version}");
        journal.Info($"lu depuis : {theme}");
        journal.Info($"inscrit   : {definition.SourcePath}");
        journal.Blank();

        var planned = Program.Planifier(definition, journal);

        // Le rappel au système est fait ICI et non par le socle.
        //
        // Réinstaller sur une machine déjà à jour ne changeait rien de
        // visible : le plan étant vide, le socle sortait par « déjà dans
        // l'état visé » sans prévenir Windows. Or relancer une
        // installation veut dire reposer l'état, que le registre ait
        // bougé ou non — les fichiers, eux, viennent d'être recopiés, et
        // le cache d'icônes garde les anciennes images.
        int code = planned.Count == 0
            ? Vide(journal, commit)
            : Program.Execute(definition.Name, planned, commit, journal, null);

        if (code != 0 || !commit) return code;

        Program.Notifier(definition, journal);

        if (retenues.Any(p => p.Cle == "demarrage")) Lancer(journal);

        journal.Step("Installé");
        journal.Info($"Dossier : {Racine}");
        journal.Info("Désinstaller : kurogane desinstaller --commit");

        return 0;
    }

    /// <summary>
    /// Démarre la barre et la couche bureau sans attendre l'ouverture de
    /// session suivante.
    ///
    /// Sans ça, cocher « barre et bureau », cliquer INSTALLER et ne rien
    /// voir : l'installation venait en plus de redémarrer l'Explorateur,
    /// qui remettait la barre et le bureau de Windows en place. Personne
    /// n'a envie de fermer sa session pour voir le résultat de ce qu'il
    /// vient d'installer.
    ///
    /// Le doublon est écarté par les pièces elles-mêmes : chacune prend
    /// un verrou nommé et s'arrête si une autre le tient déjà.
    /// </summary>
    private static void Lancer(Journal journal)
    {
        string exe = Path.Combine(Racine, "kuroganew.exe");
        string theme = Path.Combine(Racine, "themes");

        if (!File.Exists(exe))
        {
            journal.Warn("kuroganew.exe introuvable : les pièces ne sont pas lancées.");
            return;
        }

        string? fichier = Directory.Exists(theme)
            ? Directory.GetFiles(theme, "*.json").FirstOrDefault()
            : null;

        if (fichier is null)
        {
            journal.Warn("Aucun thème installé : les pièces ne sont pas lancées.");
            return;
        }

        foreach (string piece in new[] { "barre", "bureau" })
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = $"{piece} --theme \"{fichier}\"",
                    WorkingDirectory = Racine,
                    UseShellExecute = false,
                });

                journal.Ok($"{piece} lancée.");
            }
            catch (Exception ex)
            {
                journal.Warn($"{piece} non lancée : {ex.Message}");
            }
        }
    }

    private static int Vide(Journal journal, bool commit)
    {
        journal.Warn("Aucune clé à écrire : le registre est déjà à l'état visé.");
        journal.Info(commit
            ? "Les fichiers ont été recopiés et l'état va être reposé."
            : "Rien n'a été écrit.");
        journal.Blank();

        return 0;
    }

    /// <summary>
    /// Charge le thème et annule ce qui n'a pas été retenu.
    ///
    /// Trois repères, et ils ne pointent pas tous au même endroit tant
    /// que la copie n'est pas faite :
    ///
    /// <list type="bullet">
    /// <item><c>BaseDirectory</c> sert à TROUVER les ressources. En
    /// simulation il reste à la source, sinon les modules chercheraient
    /// un fond d'écran dans un dossier encore vide et la simulation
    /// échouerait sur un fichier pourtant bien présent.</item>
    /// <item><c>SourcePath</c> est ÉCRIT dans les lignes de commande du
    /// registre. Il vise la destination dès la simulation, sinon le plan
    /// annoncerait un chemin que l'application n'écrira pas.</item>
    /// <item><c>RacineOutil</c> dit où l'exécutable se trouvera. Sans
    /// lui, les modules déduisaient le lanceur du processus en cours —
    /// qui tourne encore depuis la source — et le registre visait un
    /// dossier qu'on venait de rendre jetable.</item>
    /// </list>
    /// </summary>
    private static ThemeDefinition? Composer(Journal journal, string source,
                                             string destination, bool copie,
                                             List<Piece> retenues)
    {
        ThemeDefinition definition;

        try
        {
            definition = ThemeDefinition.Load(source);
        }
        catch (Exception ex)
        {
            journal.Error(ex.Message);
            return null;
        }

        definition.SourcePath = destination;
        definition.RacineOutil = Racine;

        // La base ne reste à la source que si la destination n'a rien à
        // offrir — une première installation. Dès que les ressources y
        // sont, c'est elle qui sert, y compris en simulation.
        //
        // La première version gardait toujours la source en simulation, et
        // sur une machine DÉJÀ installée le plan s'affichait à l'envers :
        // il proposait de ramener les icônes vers le dossier de
        // compilation. Une simulation qui annonce le contraire de ce qui
        // va se produire est pire que pas de simulation du tout.
        if (copie || DestinationPrete)
            definition.BaseDirectory = Path.GetDirectoryName(destination) ?? "";

        foreach (var piece in Pieces.Where(p => !retenues.Contains(p)))
            piece.Retirer(definition);

        // Le démarrage ne figure dans aucun thème livré : c'est une
        // décision d'installation, pas une décision de thème.
        if (retenues.Any(p => p.Cle == "demarrage"))
            definition.Demarrage = new DemarrageSection { Barre = true, Bureau = true };

        return definition;
    }

    /// <summary>
    /// Demande pièce par pièce. Sans console — un double-clic sur
    /// l'exécutable fenêtré — la question n'a personne pour y répondre :
    /// on retient tout et on le dit.
    /// </summary>
    private static List<Piece> Choisir(Journal journal)
    {
        if (Console.IsInputRedirected)
        {
            journal.Warn("Pas de saisie possible : toutes les pièces sont retenues.");
            journal.Info("Utiliser --tout pour le dire explicitement.");
            journal.Blank();
            return Pieces.ToList();
        }

        journal.Step("Que faut-il poser ?");
        journal.Info("Entrée pour accepter, « n » pour écarter.");
        journal.Blank();

        var retenues = new List<Piece>();

        foreach (var piece in Pieces)
        {
            Console.Write($"    {piece.Titre} — {piece.Detail} ? [O/n] ");

            string reponse = (Console.ReadLine() ?? "").Trim().ToLowerInvariant();

            if (reponse is "n" or "non" or "no") continue;

            retenues.Add(piece);
        }

        Console.WriteLine();
        return retenues;
    }

    /// <summary>
    /// Arrête les pièces qui tournent depuis le dossier d'installation.
    ///
    /// Sans ça, réinstaller par-dessus une barre en cours échoue :
    /// Windows refuse d'écraser un exécutable en cours d'exécution, et
    /// la copie s'arrête au milieu.
    ///
    /// Fermeture et non arrêt brutal, pour une raison précise : la
    /// couche bureau RÉVEILLE la vue de Windows dans son « finally ».
    /// Tuée, elle laisserait le bureau endormi et l'utilisateur sans
    /// icônes — un dégât qu'une réinstallation n'a aucune raison de
    /// causer. L'arrêt brutal reste en dernier recours, et il est dit.
    ///
    /// Seules les pièces de CE dossier sont touchées : une copie lancée
    /// d'ailleurs ne gêne pas la nôtre, et l'arrêter serait un excès de
    /// zèle.
    /// </summary>
    private static void Arreter(Journal journal)
    {
        var pieces = new List<System.Diagnostics.Process>();
        int opaques = 0;

        foreach (var processus in System.Diagnostics.Process.GetProcessesByName("kuroganew"))
        {
            try
            {
                string? chemin = processus.MainModule?.FileName;

                if (chemin is not null
                    && chemin.StartsWith(Racine, StringComparison.OrdinalIgnoreCase))
                    pieces.Add(processus);
            }
            catch (Exception)
            {
                // Lire le module d'un processus ÉLEVÉ est refusé à un
                // processus ordinaire. On ne sait donc pas d'où il vient,
                // et on ne pourrait pas le fermer de toute façon : Windows
                // interdit d'envoyer un message à une fenêtre de niveau
                // d'intégrité supérieur. Compté et signalé, pas ignoré —
                // c'est exactement ce qui faisait échouer la copie sans
                // qu'on sache pourquoi.
                opaques++;
            }
        }

        journal.Step("Pièces en cours depuis le dossier d'installation");

        if (opaques > 0)
        {
            journal.Warn($"{opaques} processus kuroganew hors de portée.");
            journal.Info("Ils tournent avec des droits plus élevés que cet");
            journal.Info("installateur, qui ne peut ni les lire ni les fermer.");
            journal.Info("Ferme-les et relance-les depuis un terminal ORDINAIRE :");
            journal.Info("la barre et la couche bureau n'ont aucun besoin de");
            journal.Info("droits administrateur, et en ont plusieurs inconvénients.");
            journal.Blank();
        }

        if (pieces.Count == 0)
        {
            // Le silence serait ambigu : « rien à arrêter » et « je n'ai
            // pas regardé » se ressemblent trop quand la copie échoue
            // juste après sur un fichier verrouillé.
            if (opaques == 0) journal.Info("aucune — rien à arrêter.");

            // Même sans pièce à arrêter, la vue peut être endormie : une
            // couche tuée lors d'une session précédente, ou un processus
            // élevé hors de portée.
            Reveiller(journal);

            journal.Blank();
            return;
        }

        foreach (var processus in pieces)
        {
            try
            {
                // CloseMainWindow ne voit pas ces fenêtres : elles sont
                // déclarées fenêtres-outils, et .NET ne les reconnaît pas
                // comme fenêtre principale. On s'adresse donc à chacune.
                int demandes = ArretNative.Fermer(processus.Id);

                if (demandes > 0 && processus.WaitForExit(6000))
                {
                    journal.Ok($"pid {processus.Id} — fermé proprement");
                    continue;
                }

                journal.Warn($"pid {processus.Id} — {demandes} fenêtre(s) "
                           + "sollicitée(s) sans réponse, arrêt forcé");
                processus.Kill();
                processus.WaitForExit(2000);
            }
            catch (Exception ex)
            {
                journal.Warn($"pid {processus.Id} — {ex.Message}");
            }
            finally
            {
                processus.Dispose();
            }
        }

        Reveiller(journal);

        journal.Blank();
    }

    /// <summary>
    /// S'assure que la vue des icônes de Windows est réveillée.
    ///
    /// La couche bureau la rend elle-même dans son <c>finally</c>, mais
    /// ce <c>finally</c> ne s'exécute pas quand il a fallu la tuer. La
    /// première désinstallation se passait bien et la seconde laissait
    /// un bureau sans icônes : la différence tenait à la façon dont la
    /// pièce s'était arrêtée, ce dont la désinstallation n'a pas à
    /// dépendre.
    ///
    /// Sans effet si la vue est déjà visible — réafficher une fenêtre
    /// affichée ne fait rien — donc inconditionnel.
    /// </summary>
    private static void Reveiller(Journal journal)
    {
        try
        {
            IntPtr vue = Kurogane.Native.BureauNative.VueIcones();

            if (vue == IntPtr.Zero) return;

            Kurogane.Native.BureauNative.Reveiller(vue);
            journal.Ok("Vue des icônes de Windows rendue.");
        }
        catch (Exception ex)
        {
            journal.Warn($"Réveil du bureau : {ex.Message}");
        }
    }

    /// <summary>
    /// Copie les exécutables, les thèmes et les ressources.
    ///
    /// Ces fichiers ne passent PAS par le socle : il capture des clés de
    /// registre, pas des fichiers. La désinstallation les retire donc
    /// elle-même, et c'est dit plutôt que tu.
    /// </summary>
    private static bool Copier(Journal journal, string source)
    {
        journal.Step("Copie des fichiers");

        try
        {
            Directory.CreateDirectory(Racine);

            foreach (string fichier in Directory.GetFiles(source, "kurogane*.exe"))
            {
                string vers = Path.Combine(Racine, Path.GetFileName(fichier));

                // Un exécutable ne peut pas s'écraser lui-même. C'est la
                // DESTINATION qu'il faut comparer : la première version
                // comparait la source, qui est le même fichier dès qu'on
                // installe depuis le dossier où l'on tourne — et
                // kurogane.exe n'était alors jamais copié.
                if (string.Equals(vers, Environment.ProcessPath,
                                  StringComparison.OrdinalIgnoreCase))
                {
                    journal.Warn($"{Path.GetFileName(fichier)} — déjà en place, "
                               + "c'est lui qui tourne");
                    continue;
                }

                File.Copy(fichier, vers, overwrite: true);
                journal.Ok(Path.GetFileName(fichier));
            }

            foreach (string dossier in new[] { "themes", "assets" })
            {
                string de = Path.Combine(source, dossier);
                if (!Directory.Exists(de)) continue;

                int compte = CopierArbre(de, Path.Combine(Racine, dossier));
                journal.Ok($"{dossier}\\ — {compte} fichier(s)");
            }

            journal.Blank();
            return true;
        }
        catch (Exception ex)
        {
            journal.Error($"{ex.GetType().Name} : {ex.Message}");
            return false;
        }
    }

    private static int CopierArbre(string de, string vers)
    {
        Directory.CreateDirectory(vers);

        int compte = 0;

        foreach (string fichier in Directory.GetFiles(de))
        {
            File.Copy(fichier, Path.Combine(vers, Path.GetFileName(fichier)),
                      overwrite: true);
            compte++;
        }

        foreach (string sous in Directory.GetDirectories(de))
            compte += CopierArbre(sous, Path.Combine(vers, Path.GetFileName(sous)));

        return compte;
    }

    // ----------------------------------------------------- désinstallation

    /// <summary>
    /// Retire Kurogane : les pièces, les clés, puis les fichiers.
    ///
    /// L'ordre n'est pas négociable, et c'est tout l'intérêt d'en faire
    /// un seul geste. Les pièces d'abord, parce que la couche bureau
    /// réveille la vue de Windows en se fermant et qu'un exécutable en
    /// cours ne s'efface pas. Les clés ensuite, tant que les points de
    /// restauration existent encore — ils vivent dans le dossier qu'on
    /// s'apprête à supprimer. Les fichiers en dernier.
    ///
    /// Avant, il fallait connaître trois commandes et leur ordre, et
    /// rien ne le disait. Un mod qu'on ne sait pas retirer simplement
    /// n'est pas livrable.
    ///
    /// Les journaux survivent : celui de la désinstallation s'écrit
    /// pendant qu'elle se déroule, et c'est la seule trace qui restera
    /// si quelque chose a mal tourné.
    /// </summary>
    internal static int Desinstaller(Journal journal, bool commit)
    {
        journal.Step("Désinstallation de Kurogane");
        journal.Info($"Dossier : {Racine}");
        journal.Blank();

        var points = Snapshot.ListAll()
                             .OrderByDescending(p => p.Snap.Id)
                             .ToList();

        int cles = points.Sum(p => p.Snap.Changes.Count);

        journal.Info($"{points.Count} point(s) de restauration, {cles} clé(s) à défaire.");
        journal.Info(Directory.Exists(Racine)
            ? "Les fichiers installés seront supprimés, sauf les journaux."
            : "Aucun fichier installé à supprimer.");
        journal.Blank();

        if (!commit)
        {
            journal.Warn("SIMULATION — rien n'a été défait ni supprimé.");
            journal.Info("Relancer avec --commit pour désinstaller.");
            return 0;
        }

        Arreter(journal);

        // --- les clés, du plus récent au plus ancien ---------------------
        //
        // Chaque point enregistre l'état d'AVANT son application. Les
        // remonter dans l'ordre inverse de leur pose ramène à l'état
        // initial ; les prendre dans l'autre sens réécrirait des valeurs
        // intermédiaires par-dessus les originales.
        if (points.Count > 0)
        {
            journal.Step("Retour de l'état du système");

            int defaites = 0, echecs = 0;

            foreach (var (_, point) in points)
                foreach (var changement in Enumerable.Reverse(point.Changes))
                {
                    try { Changes.Revert(changement); defaites++; }
                    catch (Exception ex)
                    {
                        echecs++;
                        journal.Error($"{changement.Target} : {ex.Message}");
                    }
                }

            journal.Ok($"{defaites} clé(s) défaite(s)"
                     + (echecs > 0 ? $", {echecs} en échec" : ""));

            Kurogane.Native.NativeMethods.BroadcastThemeChange();
            Kurogane.Native.NativeMethods.RefreshShellIcons();

            journal.Ok("Shell prévenu.");
            journal.Blank();
        }

        // --- les fichiers ------------------------------------------------
        if (!Directory.Exists(Racine))
        {
            journal.Step("Terminé.");
            journal.Info("Rien à supprimer : aucun fichier installé.");
            return 0;
        }

        if (string.Equals(
                Path.GetDirectoryName(Environment.ProcessPath ?? "")?.TrimEnd('\\'),
                Racine.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            journal.Warn("L'outil tourne depuis le dossier à supprimer.");
            journal.Info("Les clés sont défaites ; les fichiers restent.");
            journal.Info("Relance la désinstallation depuis une copie ailleurs,");
            journal.Info($"ou supprime {Racine} à la main.");
            return 0;
        }

        journal.Step("Suppression des fichiers");

        int supprimes = 0;

        foreach (string entree in Directory.GetFileSystemEntries(Racine))
        {
            // Les journaux restent : celui de cette désinstallation s'y
            // écrit en ce moment même.
            if (string.Equals(Path.GetFileName(entree), "logs",
                              StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                if (Directory.Exists(entree)) Directory.Delete(entree, recursive: true);
                else File.Delete(entree);

                supprimes++;
            }
            catch (Exception ex)
            {
                journal.Warn($"{Path.GetFileName(entree)} : {ex.Message}");
            }
        }

        journal.Ok($"{supprimes} élément(s) supprimé(s).");
        journal.Blank();
        journal.Step("Terminé.");
        journal.Info("Les journaux sont conservés.");
        journal.Info("Un redémarrage de l'Explorateur achèvera le retour visuel :");
        journal.Info("  Stop-Process -Name explorer");

        return 0;
    }
}
