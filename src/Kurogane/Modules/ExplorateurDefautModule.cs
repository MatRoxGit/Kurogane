using Kurogane.Core;
using Kurogane.Theme;
using Microsoft.Win32;

namespace Kurogane.Modules;

/// <summary>
/// Désigne Kurogane comme ouvreur de dossiers.
///
/// Quinze clés en HKCU, sans élévation : trois pour les dossiers,
/// établies par <c>probe-explorateur --ouverture</c> le 2 novembre 2026,
/// puis trois par nœud de l'espace de noms, vérifiées le 11 décembre.
///
/// Le thème commande le module par <c>explorateur.defaut</c>, donc
/// <c>apply</c> pose la désignation et <c>restore</c> la retire avec le
/// reste. La commande <c>explorateur --defaut</c> fait la même chose en
/// passant outre le thème, pour l'essayer sans l'y inscrire.
///
/// Pour les dossiers :
///
/// <code>
/// Directory\shell                    (défaut) = kurogane
/// Directory\shell\kurogane           (défaut) = Ouvrir avec Kurogane
/// Directory\shell\kurogane\command   (défaut) = "exe" explorateur "%1" --theme "…"
/// </code>
///
/// Ce qui compte est la <b>désignation</b>, pas le nom du verbe.
/// <c>HKLM\Software\Classes\Directory\shell</c> vaut <c>none</c> : Windows
/// déclare qu'un dossier n'a pas de verbe par défaut, et définir un verbe
/// « open » sans le désigner ne déclenche rien. La sonde avait d'abord
/// conclu à tort que les associations ne gouvernaient pas l'ouverture d'un
/// dossier, faute d'avoir visé cette valeur.
///
/// UCPD — le pilote qui protège les associations de Microsoft — n'intercepte
/// aucune de ces écritures : mesuré par un essai d'écriture, relecture et
/// suppression avant toute conclusion.
///
/// Le retour arrière est une <b>suppression</b>, puisque la valeur par
/// défaut de <c>Directory\shell</c> n'existait pas en HKCU. C'est
/// exactement le cas que le socle traite depuis le début.
/// </summary>
public sealed class ExplorateurDefautModule : IThemeModule
{
    private const string Racine = @"Software\Classes\Directory\shell";
    private const string Verbe = "kurogane";

    /// <summary>
    /// Les nœuds de l'espace de noms à désigner en plus des dossiers.
    ///
    /// Même structure que <c>Directory</c>, sur le <c>shell</c> de leur
    /// CLSID : la sonde du 29 novembre a relevé que « Ce PC » y déclare
    /// déjà <c>none</c> en HKLM, exactement comme un dossier, et que les
    /// autres n'ont pas de clé du tout. HKCU prime, donc une désignation
    /// y suffit sans élévation.
    ///
    /// La commande porte le nom d'analyse en dur plutôt que <c>%1</c> :
    /// ces nœuds n'ont pas de chemin de fichier, et ce que le shell
    /// substituerait à <c>%1</c> n'est pas garanti. Chaque clé ne vaut
    /// que pour son nœud, donc rien n'est perdu à l'écrire.
    /// </summary>
    private static readonly (string Nom, string Clsid)[] Noeuds =
    {
        ("Ce PC",          "{20D04FE0-3AEA-1069-A2D8-08002B30309D}"),
        ("Corbeille",      "{645FF040-5081-101B-9F08-00AA002F954E}"),
        ("Réseau",         "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}"),
        ("Bibliothèques",  "{031E4825-7B94-4DC3-B131-E946B44C8DD5}"),
    };

    public string Name => "explorateur-defaut";
    public int Level => 1;

    public bool AppliesTo(ThemeDefinition theme) => theme.Explorateur?.Defaut == true;

    public IEnumerable<IChange> Plan(ThemeDefinition theme)
    {
        string exe = Lanceur(theme);

        // Le thème est passé en argument : sans lui, un dossier ouvert
        // depuis le shell s'afficherait sans couleurs ni icônes.
        string commande = theme.SourcePath.Length > 0
            ? $"\"{exe}\" explorateur \"%1\" --theme \"{theme.SourcePath}\""
            : $"\"{exe}\" explorateur \"%1\"";

        yield return new RegistryChange
        {
            Module = Name, Hive = RegistryHive.CurrentUser, SubKey = Racine,
            Name = "", Kind = RegistryValueKind.String, NewValue = Verbe,
            Description = "Verbe par défaut des dossiers : kurogane",
        };

        yield return new RegistryChange
        {
            Module = Name, Hive = RegistryHive.CurrentUser,
            SubKey = $@"{Racine}\{Verbe}",
            Name = "", Kind = RegistryValueKind.String,
            NewValue = "Ouvrir avec Kurogane",
            Description = "Libellé du verbe",
        };

        yield return new RegistryChange
        {
            Module = Name, Hive = RegistryHive.CurrentUser,
            SubKey = $@"{Racine}\{Verbe}\command",
            Name = "", Kind = RegistryValueKind.String, NewValue = commande,
            Description = "Commande appelée par le shell",
        };

        foreach (var (nom, clsid) in Noeuds)
        {
            string racine = $@"Software\Classes\CLSID\{clsid}\shell";
            string analyse = $"::{clsid}";

            string appel = theme.SourcePath.Length > 0
                ? $"\"{exe}\" explorateur \"{analyse}\" --theme \"{theme.SourcePath}\""
                : $"\"{exe}\" explorateur \"{analyse}\"";

            yield return new RegistryChange
            {
                Module = Name, Hive = RegistryHive.CurrentUser, SubKey = racine,
                Name = "", Kind = RegistryValueKind.String, NewValue = Verbe,
                Description = $"Verbe par défaut de « {nom} » : kurogane",
            };

            yield return new RegistryChange
            {
                Module = Name, Hive = RegistryHive.CurrentUser,
                SubKey = $@"{racine}\{Verbe}",
                Name = "", Kind = RegistryValueKind.String,
                NewValue = $"Ouvrir {nom} avec Kurogane",
                Description = $"Libellé du verbe sur « {nom} »",
            };

            yield return new RegistryChange
            {
                Module = Name, Hive = RegistryHive.CurrentUser,
                SubKey = $@"{racine}\{Verbe}\command",
                Name = "", Kind = RegistryValueKind.String, NewValue = appel,
                Description = $"Commande d'ouverture de « {nom} »",
            };
        }
    }

    /// <summary>
    /// L'exécutable que le shell appellera.
    ///
    /// <c>kuroganew.exe</c> de préférence : même code, mais compilé en
    /// sous-système graphique. Windows crée et affiche une console pour
    /// tout processus console lancé sans terminal — avant même que notre
    /// code démarre, donc impossible à devancer de l'intérieur. Le seul
    /// remède est de ne pas en être un.
    ///
    /// À défaut, l'exécutable courant : un terminal qui clignote vaut
    /// mieux qu'un dossier qui ne s'ouvre pas.
    /// </summary>
    internal static string Lanceur(ThemeDefinition theme)
    {
        string courant = Environment.ProcessPath ?? "";

        // Le dossier d'installation prime sur celui du processus : à
        // l'installation, l'outil tourne encore depuis la source.
        string? dossier = theme.RacineOutil.Length > 0
            ? theme.RacineOutil
            : System.IO.Path.GetDirectoryName(courant);

        if (dossier is null) return courant;

        string fenetre = System.IO.Path.Combine(dossier, "kuroganew.exe");

        // L'existence se teste à la source quand on installe : la copie
        // n'est pas encore faite au moment de la simulation.
        if (System.IO.File.Exists(fenetre)) return fenetre;

        string ici = System.IO.Path.GetDirectoryName(courant) ?? "";

        return System.IO.File.Exists(System.IO.Path.Combine(ici, "kuroganew.exe"))
            ? fenetre
            : courant;
    }

    public void PostApply(ThemeDefinition theme, Journal journal)
    {
        journal.Ok("Kurogane est désigné comme ouvreur de dossiers.");

        if (!Lanceur(theme).EndsWith("kuroganew.exe", StringComparison.OrdinalIgnoreCase))
            journal.Warn("kuroganew.exe absent : un terminal apparaîtra brièvement "
                       + "à chaque ouverture. Publier avec build.ps1 le supprime.");

        journal.Info("Le double-clic sur un dossier ouvre l'explorateur Kurogane.");
        journal.Info("Ce PC, la corbeille, le réseau et les bibliothèques aussi.");
        journal.Info("Win+E reste à l'Explorateur : il passe par une autre clé,");
        journal.Info("et la stratégie qui la visait n'a rien donné.");
        journal.Blank();
        journal.Info("Pour revenir en arrière : kurogane restore --last --commit");
    }
}
