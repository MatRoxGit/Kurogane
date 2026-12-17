using System;
using System.Threading;

namespace Kurogane.Core;

/// <summary>
/// Une pièce ne tourne qu'en un exemplaire.
///
/// Deux barres superposées, ou deux couches bureau, ressemblent à une
/// panne bien plus qu'à une erreur de manipulation. Les occasions ne
/// manquent pas : l'installateur lance les pièces, la clé Run les relance
/// à l'ouverture de session, et rien n'empêche un lancement à la main
/// par-dessus.
///
/// Un mutex nommé plutôt qu'une recherche de processus : les deux pièces
/// sont le même exécutable, <c>kuroganew.exe</c>, et le nom ne les
/// distingue pas. Lire la ligne de commande d'un autre processus
/// demanderait WMI pour une question qui se répond en trois lignes.
///
/// Le verrou est local à la session Windows — deux utilisateurs connectés
/// en même temps gardent chacun le sien, ce qui est le comportement
/// voulu : la barre appartient à une session, pas à la machine.
/// </summary>
public sealed class Unique : IDisposable
{
    private readonly Mutex? _verrou;

    public bool Obtenu { get; }

    private Unique(Mutex? verrou, bool obtenu)
    {
        _verrou = verrou;
        Obtenu = obtenu;
    }

    /// <summary>
    /// Tente de prendre le verrou de cette pièce. À conserver aussi
    /// longtemps que la pièce tourne : le libérer la rouvrirait à un
    /// second exemplaire.
    /// </summary>
    public static Unique Prendre(string piece)
    {
        try
        {
            var verrou = new Mutex(initiallyOwned: false, $"Local\\kurogane-{piece}");

            // Zéro et non l'infini : on veut savoir, pas attendre.
            bool obtenu = verrou.WaitOne(0, exitContext: false);

            if (!obtenu) verrou.Dispose();

            return new Unique(obtenu ? verrou : null, obtenu);
        }
        catch (AbandonedMutexException)
        {
            // Le précédent détenteur est mort sans libérer : le verrou
            // nous revient, et c'est exactement ce qu'on veut.
            return new Unique(null, true);
        }
        catch (Exception)
        {
            // Pas de verrou possible : mieux vaut lancer la pièce que la
            // refuser pour une raison qu'on ne maîtrise pas.
            return new Unique(null, true);
        }
    }

    public void Dispose()
    {
        if (_verrou is null) return;

        try { _verrou.ReleaseMutex(); } catch (Exception) { }

        _verrou.Dispose();
    }
}
