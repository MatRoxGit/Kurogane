using System.Collections.Generic;
using System.IO;
using Kurogane.Core;
using Kurogane.Theme;
using Microsoft.Win32;

namespace Kurogane.Modules;

/// <summary>
/// Lance la barre et la couche bureau à l'ouverture de session.
///
/// Une valeur par pièce sous <c>Run</c>, en HKCU, sans élévation. Le
/// socle les capture et les défait comme n'importe quelle autre clé :
/// c'est précisément pour ça qu'elles passent par un module plutôt que
/// par une écriture de l'installateur.
///
/// <c>kuroganew.exe</c> et non <c>kurogane.exe</c> : ces deux commandes
/// ouvrent une fenêtre, et Windows créerait une console pour un processus
/// console lancé sans terminal — une console noire à chaque ouverture de
/// session, que personne n'a demandée.
///
/// Rien n'est posé pour l'explorateur : il n'a pas à tourner en
/// permanence, il s'ouvre quand on ouvre un dossier.
/// </summary>
public sealed class DemarrageModule : IThemeModule
{
    private const string Racine =
        @"Software\Microsoft\Windows\CurrentVersion\Run";

    public string Name => "demarrage";
    public int Level => 1;

    public bool AppliesTo(ThemeDefinition theme) =>
        theme.Demarrage is { } d && (d.Barre == true || d.Bureau == true);

    public IEnumerable<IChange> Plan(ThemeDefinition theme)
    {
        var d = theme.Demarrage!;

        string exe = ExplorateurDefautModule.Lanceur(theme);
        string chemin = theme.SourcePath;

        if (d.Barre == true)
            yield return Entree("Kurogane-barre", exe, "barre", chemin,
                                "Barre Kurogane à l'ouverture de session");

        if (d.Bureau == true)
            yield return Entree("Kurogane-bureau", exe, "bureau", chemin,
                                "Couche bureau Kurogane à l'ouverture de session");
    }

    private RegistryChange Entree(string nom, string exe, string commande,
                                  string theme, string description) => new()
    {
        Module = Name,
        Hive = RegistryHive.CurrentUser,
        SubKey = Racine,
        Name = nom,
        Kind = RegistryValueKind.String,
        NewValue = theme.Length > 0
            ? $"\"{exe}\" {commande} --theme \"{theme}\""
            : $"\"{exe}\" {commande}",
        Description = description,
    };

    public void PostApply(ThemeDefinition theme, Journal journal)
    {
        journal.Ok("Lancement à l'ouverture de session posé.");
        journal.Info("Les pièces démarreront à la prochaine ouverture.");
        journal.Info("Pour les retirer : kurogane restore --last --commit");
    }
}
