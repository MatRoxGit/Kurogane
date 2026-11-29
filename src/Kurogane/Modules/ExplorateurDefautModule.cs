using Kurogane.Core;
using Kurogane.Theme;
using Microsoft.Win32;

namespace Kurogane.Modules;

/// <summary>
/// Désigne Kurogane comme ouvreur de dossiers.
///
/// Trois clés en HKCU, sans élévation, établies par
/// <c>probe-explorateur --ouverture</c> le 2 novembre 2026 :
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

    public string Name => "explorateur-defaut";
    public int Level => 1;

    public bool AppliesTo(ThemeDefinition theme) => theme.Explorateur?.Defaut == true;

    public IEnumerable<IChange> Plan(ThemeDefinition theme)
    {
        string exe = Lanceur();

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
    private static string Lanceur()
    {
        string courant = Environment.ProcessPath ?? "";
        if (courant.Length == 0) return "";

        string? dossier = System.IO.Path.GetDirectoryName(courant);
        if (dossier is null) return courant;

        string fenetre = System.IO.Path.Combine(dossier, "kuroganew.exe");

        return System.IO.File.Exists(fenetre) ? fenetre : courant;
    }

    public void PostApply(ThemeDefinition theme, Journal journal)
    {
        journal.Ok("Kurogane est désigné comme ouvreur de dossiers.");

        if (!Lanceur().EndsWith("kuroganew.exe", StringComparison.OrdinalIgnoreCase))
            journal.Warn("kuroganew.exe absent : un terminal apparaîtra brièvement "
                       + "à chaque ouverture. Publier avec build.ps1 le supprime.");

        journal.Info("Le double-clic sur un dossier ouvre l'explorateur Kurogane.");
        journal.Info("Win+E reste à l'Explorateur : il passe par une autre clé,");
        journal.Info("et la stratégie qui la visait n'a rien donné.");
        journal.Blank();
        journal.Info("Pour revenir en arrière : kurogane restore --last --commit");
    }
}
