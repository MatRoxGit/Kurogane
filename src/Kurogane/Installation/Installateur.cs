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
        if (commit && !Copier(journal, source)) return 1;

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

        if (planned.Count == 0)
        {
            journal.Warn("Aucune modification à appliquer.");
            journal.Blank();
            journal.Ok(commit ? "Fichiers installés." : "Rien n'a été écrit.");
            return 0;
        }

        return Program.Execute(definition.Name, planned, commit, journal,
            j =>
            {
                // Le rappel des modules D'ABORD : c'est lui qui prévient le
                // shell, repose le fond d'écran, purge le cache d'icônes et
                // redémarre l'Explorateur. La première version de cette
                // coquille l'avait remplacé par les trois lignes qui
                // suivent, et l'installation ne se voyait nulle part.
                Program.Notifier(definition, j);

                j.Step("Installé");
                j.Info($"Dossier : {Racine}");
                j.Info("Désinstaller : kurogane desinstaller --commit");
            });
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
    /// Retire les fichiers installés. Les clés, elles, se défont par
    /// <c>restore</c> : il y a un point de restauration par application,
    /// et c'est lui qui sait ce qui a été écrit.
    ///
    /// Les deux ne sont pas fusionnés, et c'est voulu. Supprimer des
    /// fichiers est irréversible ; défaire des clés ne l'est pas. Les
    /// mêler dans une seule commande ferait porter à la seconde le risque
    /// de la première.
    /// </summary>
    internal static int Desinstaller(Journal journal, bool commit)
    {
        journal.Step("Désinstallation");

        if (!Directory.Exists(Racine))
        {
            journal.Warn($"Rien d'installé dans {Racine}.");
            return 0;
        }

        journal.Info($"Dossier : {Racine}");
        journal.Blank();
        journal.Warn("Les clés de registre ne sont PAS retirées ici.");
        journal.Info("Elles se défont par : kurogane restore --last --commit");
        journal.Info("À faire AVANT de supprimer les fichiers : le point de");
        journal.Info("restauration référence des icônes de ce dossier.");
        journal.Blank();

        if (!commit)
        {
            journal.Warn("SIMULATION — rien n'a été supprimé.");
            journal.Info("Relancer avec --commit pour supprimer le dossier.");
            return 0;
        }

        if (string.Equals(
                Path.GetDirectoryName(Environment.ProcessPath ?? "")?.TrimEnd('\\'),
                Racine.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            journal.Error("L'outil tourne depuis le dossier à supprimer.");
            journal.Info("Relancer la désinstallation depuis une copie ailleurs.");
            return 1;
        }

        try
        {
            Directory.Delete(Racine, recursive: true);
            journal.Ok("Dossier supprimé.");
            return 0;
        }
        catch (Exception ex)
        {
            journal.Error($"{ex.GetType().Name} : {ex.Message}");
            return 1;
        }
    }
}
