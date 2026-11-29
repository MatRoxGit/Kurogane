using System.IO;
using System.Threading;
using Kurogane.Native;

namespace Kurogane.Explorateur;

/// <summary>
/// Un chemin de disque passe par <see cref="SourceFichiers"/>, tout le
/// reste par l'espace de noms du shell.
///
/// « Ce PC », « Réseau », la corbeille, le panneau de configuration : ce
/// que l'utilisateur ouvre comme des dossiers sans que ç'en soient. La
/// sonde du 29 novembre a établi que l'énumération COM les atteint tous,
/// et qu'une partie de leur contenu n'a <b>aucun chemin de fichier</b> —
/// donc que <c>SourceFichiers</c>, qui ne sait raisonner qu'en chemins, ne
/// pouvait pas suffire.
///
/// Composition plutôt que remplacement : le listage du disque est éprouvé,
/// mesuré, et porte la virtualisation. Le refaire en COM pour l'uniformité
/// coûterait cher et ne rendrait rien. Ici, un dossier réel atteint depuis
/// « Ce PC » retombe naturellement sur le code habituel, parce que le
/// shell rend un vrai chemin pour un vrai dossier.
/// </summary>
public sealed class SourceHybride : ISourceNoeuds
{
    private readonly SourceFichiers _disque = new();

    /// <summary>
    /// Les nœuds que Windows montre en tête de son volet, avec deux noms
    /// chacun.
    ///
    /// <c>::{CLSID}</c> est la forme canonique : c'est celle que
    /// l'Explorateur écrit lui-même dans ses raccourcis, elle ne dépend
    /// ni de la langue ni de la version, et le parseur du bureau la
    /// résout toujours. <c>shell:</c> est une commodité d'interface,
    /// comprise par la boîte « Exécuter » — mais pas garantie par
    /// <c>SHCreateItemFromParsingName</c>, qui l'a refusée au premier
    /// essai et a fait disparaître les cinq nœuds sans un mot.
    ///
    /// On essaie donc la forme canonique d'abord et l'autre ensuite,
    /// plutôt que de parier sur une seule.
    /// </summary>
    private static readonly (string Libelle, string Clsid, string Commodite, string Icone)[] Noeuds =
    {
        ("CE PC",         "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
                          "shell:MyComputerFolder",    "ce-pc"),
        ("BIBLIOTHÈQUES", "::{031E4825-7B94-4DC3-B131-E946B44C8DD5}",
                          "shell:Libraries",           "bibliotheque"),
        ("RÉSEAU",        "::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}",
                          "shell:NetworkPlacesFolder", "reseau"),
        ("CORBEILLE",     "::{645FF040-5081-101B-9F08-00AA002F954E}",
                          "shell:RecycleBinFolder",    "corbeille-vide"),
        // La vue CLASSIQUE, pas la vue par catégories. Les catégories
        // (« Apparence et personnalisation »…) ne sont pas des dossiers
        // qu'on énumère : l'Explorateur y dessine une page à lui, et une
        // énumération COM n'y trouve rien — d'où les huit dossiers vides
        // du premier essai. La vue classique, elle, contient les applets
        // eux-mêmes.
        ("PANNEAU",       "::{21EC2020-3AEA-1069-A2DD-08002B30309D}",
                          "shell:ControlPanelFolder",  "parametres"),
    };

    /// <summary>
    /// Vrai si ce chemin est un vrai dossier du disque. C'est la seule
    /// question qui décide de la source : tout ce qui n'y répond pas est
    /// un nom d'analyse, y compris un chemin de fichier supprimé — auquel
    /// cas le shell dira lui-même qu'il n'y a rien.
    /// </summary>
    private static bool SurDisque(string chemin) =>
        chemin.Length > 0 && Directory.Exists(chemin);

    public IReadOnlyList<Racine> Racines()
    {
        var liste = new List<Racine>();

        foreach (var (libelle, clsid, commodite, icone) in Noeuds)
        {
            // Un nœud absent de cette version de Windows est écarté plutôt
            // que d'offrir une branche qui ne s'ouvre pas. Mais écarter
            // sur un seul essai, c'est confondre « absent » et « mal
            // nommé » : les deux formes sont tentées.
            var element = EspaceNomsNative.Element(clsid)
                       ?? EspaceNomsNative.Element(commodite);

            if (element is null) continue;

            // Le nom d'analyse rendu par le shell vaut mieux que le nôtre :
            // c'est celui qu'il nous redonnera à chaque navigation.
            string chemin = element.Analyse.Length > 0 ? element.Analyse : clsid;

            liste.Add(new Racine("SYSTÈME", libelle, chemin, icone));
        }

        liste.AddRange(_disque.Racines());

        return liste;
    }

    public async Task<Listage> Lister(string chemin, Visibilite visibilite,
                                      CancellationToken jeton)
    {
        if (SurDisque(chemin)) return await _disque.Lister(chemin, visibilite, jeton);

        var horloge = System.Diagnostics.Stopwatch.StartNew();

        var entrees = await Task.Run(
            () => Convertir(EspaceNomsNative.Enfants(chemin), visibilite), jeton)
            .ConfigureAwait(false);

        horloge.Stop();

        return new Listage(entrees, 0, horloge.ElapsedMilliseconds);
    }

    public async Task<IReadOnlyList<Entree>> Dossiers(string chemin,
                                                      Visibilite visibilite,
                                                      CancellationToken jeton)
    {
        if (SurDisque(chemin)) return await _disque.Dossiers(chemin, visibilite, jeton);

        var dossiers = await Task.Run(
            () => Convertir(EspaceNomsNative.Enfants(chemin), visibilite)
                      .Where(e => e.EstDossier)
                      .ToList(), jeton)
            .ConfigureAwait(false);

        return dossiers;
    }

    /// <summary>
    /// Traduit les éléments du shell en entrées.
    ///
    /// Le chemin retenu est celui du disque quand il existe, le nom
    /// d'analyse sinon. C'est ce qui fait retomber la navigation sur le
    /// listage ordinaire dès qu'on atteint un vrai dossier.
    /// </summary>
    private static List<Entree> Convertir(IReadOnlyList<ElementShell> elements,
                                          Visibilite visibilite)
    {
        var entrees = new List<Entree>();

        foreach (var element in elements)
        {
            // Les éléments virtuels n'ont pas d'attribut système lisible :
            // seule la discrétion est connue.
            if (visibilite.Ecarter(element.Cachee, false)) continue;

            string chemin = element.Chemin.Length > 0 ? element.Chemin : element.Analyse;

            entrees.Add(new Entree(
                Nom: element.Nom,
                Chemin: chemin,
                EstDossier: element.Dossier,
                Taille: 0,
                Modifie: default,
                Cachee: element.Cachee,
                Virtuel: element.Virtuel));
        }

        var comparateur = StringComparer.CurrentCultureIgnoreCase;

        entrees.Sort((a, b) => a.EstDossier == b.EstDossier
            ? comparateur.Compare(a.Nom, b.Nom)
            : a.EstDossier ? -1 : 1);

        return entrees;
    }

    public string? Parent(string chemin)
    {
        if (SurDisque(chemin)) return _disque.Parent(chemin);

        var ascendance = EspaceNomsNative.Ascendance(chemin);

        return ascendance.Count > 0 ? ascendance[0].Analyse : null;
    }

    public IReadOnlyList<(string Libelle, string Chemin)> Segments(string chemin)
    {
        if (SurDisque(chemin)) return _disque.Segments(chemin);

        var segments = new List<(string, string)>();

        // L'ascendance vient du plus proche au plus lointain ; le fil
        // d'Ariane se lit dans l'autre sens.
        foreach (var parent in EspaceNomsNative.Ascendance(chemin).Reverse())
            if (parent.Nom.Length > 0)
                segments.Add((parent.Nom, parent.Analyse));

        if (EspaceNomsNative.Element(chemin) is { } courant && courant.Nom.Length > 0)
            segments.Add((courant.Nom, courant.Analyse));

        return segments;
    }
}
