using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Kurogane.Explorateur;

/// <summary>
/// Panneau en grille qui ne matérialise que les cartes visibles.
///
/// Mesuré avant d'être écrit : sur C:\Windows\System32 et ses 4686 entrées,
/// la lecture prenait 65 ms et le rendu 671 ms — 560 et 1806 ms à froid. Le
/// coût n'était pas le disque mais l'instanciation de 4686 contrôles WPF.
///
/// WPF fournit VirtualizingStackPanel, qui empile en une colonne. Pour une
/// grille il faut écrire le sien. Le cas est ici simple : les cartes ont
/// toutes la même taille, donc la position de l'élément n se calcule au lieu
/// de se mesurer, et IScrollInfo peut répondre sans rien matérialiser.
/// </summary>
public sealed class PanneauCartes : VirtualizingPanel, IScrollInfo
{
    public static readonly DependencyProperty LargeurCarteProperty =
        DependencyProperty.Register(nameof(LargeurCarte), typeof(double), typeof(PanneauCartes),
            new FrameworkPropertyMetadata(246.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty HauteurCarteProperty =
        DependencyProperty.Register(nameof(HauteurCarte), typeof(double), typeof(PanneauCartes),
            new FrameworkPropertyMetadata(72.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double LargeurCarte
    {
        get => (double)GetValue(LargeurCarteProperty);
        set => SetValue(LargeurCarteProperty, value);
    }

    public double HauteurCarte
    {
        get => (double)GetValue(HauteurCarteProperty);
        set => SetValue(HauteurCarteProperty, value);
    }

    public static readonly DependencyProperty EtirerProperty =
        DependencyProperty.Register(nameof(Etirer), typeof(bool), typeof(PanneauCartes),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty HauteurLigneProperty =
        DependencyProperty.Register(nameof(HauteurLigne), typeof(double), typeof(PanneauCartes),
            new FrameworkPropertyMetadata(28.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>
    /// Mode liste : une seule colonne, étirée sur toute la largeur.
    ///
    /// Le panneau garde la main sur la géométrie plutôt que de laisser
    /// l'élément se dimensionner : la virtualisation suppose des cellules
    /// de taille connue d'avance, sans quoi il faudrait mesurer les mille
    /// entrées d'un dossier pour savoir où commence la millième.
    /// </summary>
    public bool Etirer
    {
        get => (bool)GetValue(EtirerProperty);
        set => SetValue(EtirerProperty, value);
    }

    /// <summary>Hauteur d'une ligne en mode liste.</summary>
    public double HauteurLigne
    {
        get => (double)GetValue(HauteurLigneProperty);
        set => SetValue(HauteurLigneProperty, value);
    }

    private int _colonnes = 1;

    // La cellule effective, recalculée à chaque mesure. Tout le reste du
    // panneau raisonne sur elle et non sur les propriétés : c'est le seul
    // endroit où le mode entre en jeu.
    private double _cellL = 246;
    private double _cellH = 72;

    /// <summary>
    /// Nombre de cartes par ligne. Exposé pour la navigation au clavier :
    /// dans une grille, Haut et Bas se déplacent d'une ligne entière, pas
    /// d'un élément.
    /// </summary>
    public int Colonnes => _colonnes;
    private Size _etendue;
    private Size _fenetre;
    private Point _decalage;

    // ------------------------------------------------------------- mesure

    protected override Size MeasureOverride(Size dispo)
    {
        // Touche le générateur : sans cet accès, InternalChildren reste vide
        // et rien ne se matérialise jamais.
        _ = InternalChildren;

        var proprietaire = ItemsControl.GetItemsOwner(this);
        int total = proprietaire?.Items.Count ?? 0;

        double largeur = double.IsInfinity(dispo.Width) ? LargeurCarte : dispo.Width;
        double hauteur = double.IsInfinity(dispo.Height) ? HauteurCarte : dispo.Height;

        _colonnes = Etirer ? 1 : Math.Max(1, (int)(largeur / LargeurCarte));
        _cellL    = Etirer ? largeur : LargeurCarte;
        _cellH    = Etirer ? HauteurLigne : HauteurCarte;

        int lignes = total == 0 ? 0 : (total + _colonnes - 1) / _colonnes;

        var etendue = new Size(largeur, lignes * _cellH);
        var fenetre = new Size(largeur, hauteur);

        if (etendue != _etendue || fenetre != _fenetre)
        {
            _etendue = etendue;
            _fenetre = fenetre;
            ScrollOwner?.InvalidateScrollInfo();
        }

        // Un redimensionnement peut rendre le décalage courant hors bornes.
        Borner();

        if (total == 0)
        {
            Vider();
            return new Size(largeur, 0);
        }

        var (premier, dernier) = Visible(total);

        Materialiser(premier, dernier);
        Oublier(premier, dernier);

        return new Size(largeur, Math.Min(hauteur, etendue.Height));
    }

    /// <summary>
    /// Première et dernière carte à matérialiser. Une ligne de marge de part
    /// et d'autre : sans elle, une carte apparaîtrait pile au moment où elle
    /// entre à l'écran, et le défilement accrocherait.
    /// </summary>
    private (int Premier, int Dernier) Visible(int total)
    {
        int ligneHaut = Math.Max(0, (int)(_decalage.Y / _cellH) - 1);
        int ligneBas  = (int)((_decalage.Y + _fenetre.Height) / _cellH) + 1;

        int premier = ligneHaut * _colonnes;
        int dernier = Math.Min(total - 1, (ligneBas + 1) * _colonnes - 1);

        return (Math.Min(premier, Math.Max(0, total - 1)), dernier);
    }

    private void Materialiser(int premier, int dernier)
    {
        var generateur = ItemContainerGenerator;
        var depart = generateur.GeneratorPositionFromIndex(premier);

        int rang = depart.Offset == 0 ? depart.Index : depart.Index + 1;

        using var _ = generateur.StartAt(depart, GeneratorDirection.Forward, true);

        for (int i = premier; i <= dernier; i++, rang++)
        {
            if (generateur.GenerateNext(out bool neuf) is not UIElement enfant) break;

            if (neuf)
            {
                if (rang >= InternalChildren.Count) AddInternalChild(enfant);
                else InsertInternalChild(rang, enfant);

                generateur.PrepareItemContainer(enfant);
            }

            enfant.Measure(new Size(_cellL, _cellH));
        }
    }

    /// <summary>Rend au générateur les cartes sorties de l'écran.</summary>
    private void Oublier(int premier, int dernier)
    {
        var generateur = ItemContainerGenerator;

        for (int i = InternalChildren.Count - 1; i >= 0; i--)
        {
            var position = new GeneratorPosition(i, 0);
            int index = generateur.IndexFromGeneratorPosition(position);

            if (index >= premier && index <= dernier) continue;

            generateur.Remove(position, 1);
            RemoveInternalChildRange(i, 1);
        }
    }

    private void Vider()
    {
        if (InternalChildren.Count == 0) return;

        ItemContainerGenerator.RemoveAll();
        RemoveInternalChildRange(0, InternalChildren.Count);
    }

    // ----------------------------------------------------------- placement

    protected override Size ArrangeOverride(Size finale)
    {
        var generateur = ItemContainerGenerator;

        for (int i = 0; i < InternalChildren.Count; i++)
        {
            int index = generateur.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
            if (index < 0) continue;

            int ligne   = index / _colonnes;
            int colonne = index % _colonnes;

            InternalChildren[i].Arrange(new Rect(
                colonne * _cellL,
                ligne * _cellH - _decalage.Y,
                _cellL,
                _cellH));
        }

        return finale;
    }

    /// <summary>
    /// Les indices dont la cellule croise la zone donnée, exprimée dans les
    /// coordonnées du panneau.
    ///
    /// Le calcul est arithmétique et non visuel, et c'est nécessaire : avec
    /// la virtualisation, les cartes hors écran n'existent pas comme
    /// contrôles. Un test d'intersection sur l'arbre visuel ne trouverait
    /// que ce qui est déjà affiché, et un lasso tiré en faisant défiler
    /// manquerait tout le reste.
    /// </summary>
    internal IReadOnlyList<int> IndicesDans(Rect zone)
    {
        var proprietaire = ItemsControl.GetItemsOwner(this);
        int total = proprietaire?.Items.Count ?? 0;

        if (total == 0) return Array.Empty<int>();

        // La zone est relative au panneau, donc déjà décalée du défilement.
        // On repasse en coordonnées de contenu pour retrouver les lignes.
        double haut = zone.Top    + _decalage.Y;
        double bas  = zone.Bottom + _decalage.Y;

        int ligneHaut = Math.Max(0, (int)(haut / _cellH));
        int ligneBas  = (int)(bas / _cellH);

        int colGauche = Math.Max(0, (int)(zone.Left  / _cellL));
        int colDroite = Math.Min(_colonnes - 1, (int)(zone.Right / _cellL));

        var indices = new List<int>();

        for (int ligne = ligneHaut; ligne <= ligneBas; ligne++)
            for (int colonne = colGauche; colonne <= colDroite; colonne++)
            {
                int index = ligne * _colonnes + colonne;
                if (index >= 0 && index < total) indices.Add(index);
            }

        return indices;
    }

    // ---------------------------------------------------------- IScrollInfo

    public bool CanVerticallyScroll { get; set; } = true;
    public bool CanHorizontallyScroll { get; set; }

    public double ExtentWidth  => _etendue.Width;
    public double ExtentHeight => _etendue.Height;

    public double ViewportWidth  => _fenetre.Width;
    public double ViewportHeight => _fenetre.Height;

    public double HorizontalOffset => 0;
    public double VerticalOffset   => _decalage.Y;

    public ScrollViewer? ScrollOwner { get; set; }

    private void Borner()
    {
        double max = Math.Max(0, _etendue.Height - _fenetre.Height);
        _decalage.Y = Math.Max(0, Math.Min(_decalage.Y, max));
    }

    public void SetVerticalOffset(double offset)
    {
        double max = Math.Max(0, _etendue.Height - _fenetre.Height);
        double vise = Math.Max(0, Math.Min(offset, max));

        if (Math.Abs(vise - _decalage.Y) < 0.5) return;

        _decalage.Y = vise;

        // Le décalage change la tranche visible : il faut re-mesurer, pas
        // seulement replacer, sinon on fait défiler du vide.
        InvalidateMeasure();
        ScrollOwner?.InvalidateScrollInfo();
    }

    public void SetHorizontalOffset(double offset) { }

    // Trois lignes de texte par cran de molette, comme partout ailleurs
    // dans Windows.
    private const double Pas = 48;

    public void LineUp()   => SetVerticalOffset(VerticalOffset - Pas);
    public void LineDown() => SetVerticalOffset(VerticalOffset + Pas);

    public void MouseWheelUp()   => SetVerticalOffset(VerticalOffset - Pas * 3);
    public void MouseWheelDown() => SetVerticalOffset(VerticalOffset + Pas * 3);

    public void PageUp()   => SetVerticalOffset(VerticalOffset - _fenetre.Height);
    public void PageDown() => SetVerticalOffset(VerticalOffset + _fenetre.Height);

    public void LineLeft() { }
    public void LineRight() { }
    public void MouseWheelLeft() { }
    public void MouseWheelRight() { }
    public void PageLeft() { }
    public void PageRight() { }

    public Rect MakeVisible(Visual visuel, Rect rectangle)
    {
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            if (!ReferenceEquals(InternalChildren[i], visuel)) continue;

            int index = ItemContainerGenerator.IndexFromGeneratorPosition(
                new GeneratorPosition(i, 0));

            if (index < 0) break;

            double haut = index / _colonnes * _cellH;

            if (haut < _decalage.Y) SetVerticalOffset(haut);
            else if (haut + _cellH > _decalage.Y + _fenetre.Height)
                SetVerticalOffset(haut + _cellH - _fenetre.Height);

            break;
        }

        return rectangle;
    }
}
