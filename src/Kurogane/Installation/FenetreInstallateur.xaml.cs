using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Kurogane.Core;

namespace Kurogane.Installation;

/// <summary>
/// La fenêtre d'installation.
///
/// Une coquille, et rien d'autre : elle recueille quatre booléens, les
/// passe au moteur, et affiche ce qu'il journalise. Tout ce qui décide
/// — ce qu'on copie, ce qu'on écrit, dans quel ordre, comment on défait
/// — vit dans <see cref="Installateur"/>, que le terminal appelle de la
/// même façon.
///
/// Le travail part sur un fil d'arrière-plan : la copie de trois cents
/// fichiers fige une interface qui travaille sur son propre fil, et une
/// fenêtre figée pendant une installation ressemble à une panne.
/// </summary>
public partial class FenetreInstallateur : Window
{
    private readonly string _theme;
    private readonly Dictionary<string, CheckBox> _cases = new();

    private bool _travaille;

    public FenetreInstallateur(string theme)
    {
        InitializeComponent();

        _theme = theme;

        string source = System.IO.Path.GetDirectoryName(Environment.ProcessPath ?? "") ?? "";

        Depuis.Text = $"DEPUIS   //  {source}";
        Vers.Text   = $"VERS     //  {Installateur.Racine}";

        foreach (var piece in Installateur.Pieces)
        {
            var titre = new TextBlock
            {
                Text = piece.Titre.ToUpperInvariant(),
                FontFamily = (System.Windows.Media.FontFamily)FindResource("Mono"),
                FontSize = 11,
                Foreground = (System.Windows.Media.Brush)FindResource("TexteVif"),
            };

            var detail = new TextBlock
            {
                Text = piece.Detail,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                FontFamily = (System.Windows.Media.FontFamily)FindResource("Mono"),
                FontSize = 10,
                Foreground = (System.Windows.Media.Brush)FindResource("TexteEteint"),
            };

            var pile = new StackPanel();
            pile.Children.Add(titre);
            pile.Children.Add(detail);

            var boite = new CheckBox
            {
                Style = (Style)FindResource("Case"),
                Content = pile,
            };

            _cases[piece.Cle] = boite;
            Choix.Children.Add(boite);
        }

        BtnFermer.Click  += (_, _) => Close();
        BtnQuitter.Click += (_, _) => Close();

        BtnSimuler.Click   += async (_, _) => { Desarmer(); await Lancer(commit: false); };
        BtnInstaller.Click += async (_, _) => { Desarmer(); await Lancer(commit: true); };

        BtnDesinstaller.Click += async (_, _) => await Retirer();
    }

    /// <summary>
    /// Les clés des pièces cochées, dans l'ordre du catalogue.
    /// </summary>
    private List<string> Retenues() =>
        _cases.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToList();

    /// <summary>
    /// Désinstalle, en deux clics.
    ///
    /// Le premier arme, le second exécute. Une confirmation dans le
    /// bouton plutôt qu'une boîte de dialogue : celle de Windows porte
    /// son propre habillage et jurerait au milieu de cette fenêtre, et
    /// la question — « es-tu sûr ? » — ne vaut pas une fenêtre de plus.
    ///
    /// Toute autre action désarme : revenir à SIMULER après avoir frôlé
    /// DÉSINSTALLER ne doit pas laisser le bouton chargé.
    /// </summary>
    private bool _arme;

    private async Task Retirer()
    {
        if (_travaille) return;

        if (!_arme)
        {
            _arme = true;
            BtnDesinstaller.Content = "CONFIRMER ?";
            BtnDesinstaller.Foreground =
                (System.Windows.Media.Brush)FindResource("Rouge");

            Sortie.Clear();
            Sortie.AppendText(
                "La désinstallation va arrêter les pièces, défaire toutes les"
                + Environment.NewLine
                + "clés posées depuis le premier jour, et supprimer les fichiers"
                + Environment.NewLine
                + "installés. Les journaux sont conservés." + Environment.NewLine
                + Environment.NewLine
                + "Clique à nouveau pour confirmer, ou SIMULER pour renoncer.");

            return;
        }

        Desarmer();
        await Lancer(commit: true, retirer: true);
    }

    private void Desarmer()
    {
        if (!_arme) return;

        _arme = false;
        BtnDesinstaller.Content = "DÉSINSTALLER";
        BtnDesinstaller.Foreground =
            (System.Windows.Media.Brush)FindResource("TexteVif");
    }

    private async Task Lancer(bool commit, bool retirer = false)
    {
        if (_travaille) return;

        _travaille = true;

        BtnSimuler.IsEnabled = false;
        BtnInstaller.IsEnabled = false;
        BtnDesinstaller.IsEnabled = false;

        Sortie.Clear();

        var choix = Retenues();

        // Le journal écrit déjà dans son fichier ; on s'abonne pour
        // afficher la même chose, et non pour la réécrire.
        void Afficher(string ligne) =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Sortie.AppendText(ligne + Environment.NewLine);
                Sortie.ScrollToEnd();
            }));

        int code;

        try
        {
            code = await Task.Run(() =>
            {
                using var journal = new Journal(
                    retirer ? "desinstaller"
                            : commit ? "installer" : "installer-simulation");

                journal.Echo = Afficher;

                return retirer
                    ? Installateur.Desinstaller(journal, commit: true)
                    : Installateur.Installer(journal, _theme, commit,
                                             tout: false, choix: choix);
            });
        }
        catch (Exception ex)
        {
            Afficher($"  X  {ex.GetType().Name} : {ex.Message}");
            code = 1;
        }

        _travaille = false;

        BtnSimuler.IsEnabled = true;
        BtnDesinstaller.IsEnabled = true;

        // Après une installation réussie, réinstaller par-dessus n'a pas
        // de sens tant que rien n'a changé : le bouton reste, mais la
        // simulation redevient le geste normal.
        BtnInstaller.IsEnabled = true;

        if (commit && code == 0)
            Afficher("");
    }
}
