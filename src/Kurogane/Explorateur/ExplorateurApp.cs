using System.IO;
using System.Windows;
using Kurogane.Core;
using Kurogane.Theme;

namespace Kurogane.Explorateur;

/// <summary>
/// Lance l'explorateur Kurogane.
///
/// Rien n'est écrit et rien n'est modifié dans le système : c'est une
/// fenêtre, pas un réglage. La désignation de Kurogane comme ouvreur de
/// dossiers est une commande à part, soumise au socle.
/// </summary>
public static class ExplorateurApp
{
    public static int Executer(Journal journal, ThemeDefinition? theme, string? depart)
    {
        journal.Step("Explorateur Kurogane");

        if (theme is not null)
            journal.Info($"thème « {theme.Name} » v{theme.Version}");
        else
            journal.Warn("aucun thème fourni : les cartes seront sans icônes");

        var source = new SourceHybride();

        string chemin = Resoudre(journal, depart);
        journal.Info($"départ : {chemin}");

        journal.Blank();
        journal.Info("Lecture seule : rien n'est créé, renommé ni supprimé.");
        journal.Blank();

        try
        {
            var application = new Application
            {
                ShutdownMode = ShutdownMode.OnMainWindowClose,
            };

            var fenetre = new FenetreExplorateur(theme, source, chemin);

            journal.Ok("Fenêtre ouverte. Ferme-la pour rendre la main.");
            journal.Blank();

            application.Run(fenetre);
        }
        catch (Exception ex)
        {
            journal.Error($"{ex.GetType().Name} : {ex.Message}");

            // Filet du remplacement : quand Kurogane est désigné ouvreur de
            // dossiers, c'est le shell qui nous appelle. Si notre fenêtre
            // ne démarre pas, l'utilisateur se retrouverait sans aucun
            // moyen d'ouvrir un dossier — y compris pour aller réparer.
            // L'Explorateur prend alors le relais.
            Secours(journal, chemin);
            return 1;
        }

        journal.Step("Arrêt");
        journal.Ok("Rien n'a été écrit : il n'y a aucun état à restaurer.");

        return 0;
    }

    /// <summary>
    /// Ouvre le dossier avec l'Explorateur de Windows.
    ///
    /// Le même principe que la valeur témoin des sondes : ce qui est posé
    /// en remplacement doit reproduire le comportement d'origine quand il
    /// échoue. Une surcharge oubliée, ou une version cassée de Kurogane,
    /// ne doit jamais empêcher d'ouvrir un dossier.
    /// </summary>
    private static void Secours(Journal journal, string chemin)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{chemin}\"",
                UseShellExecute = true,
            });

            journal.Warn("Repli : le dossier a été ouvert avec l'Explorateur.");
        }
        catch (Exception ex)
        {
            journal.Error($"Repli impossible : {ex.Message}");
        }
    }

    /// <summary>
    /// Un chemin absent ou introuvable ramène au profil plutôt que de faire
    /// échouer le démarrage : une fenêtre ouverte sur le mauvais dossier se
    /// corrige d'un clic, une fenêtre qui refuse de s'ouvrir ne se corrige
    /// pas du tout.
    /// </summary>
    private static string Resoudre(Journal journal, string? demande)
    {
        string profil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (demande is null) return profil;

        // Un nœud de l'espace de noms n'est pas un chemin : « Ce PC » ou
        // la corbeille ne passeraient jamais le test d'existence, et le
        // repli sur le profil les rendrait inaccessibles.
        if (!demande.Contains(Path.DirectorySeparatorChar)
            && Kurogane.Native.EspaceNomsNative.Element(demande) is not null)
            return demande;

        try
        {
            string complet = Path.GetFullPath(demande);
            if (Directory.Exists(complet)) return complet;

            // Un chemin absent peut encore être un élément du shell —
            // « ::{CLSID} » en est un, et il ressemble à tout sauf à un
            // dossier.
            if (Kurogane.Native.EspaceNomsNative.Element(demande) is not null)
                return demande;

            journal.Warn($"dossier introuvable : {complet}");
        }
        catch (Exception ex)
        {
            journal.Warn($"chemin invalide : {ex.Message}");
        }

        journal.Info("repli sur le dossier du profil.");
        return profil;
    }
}
