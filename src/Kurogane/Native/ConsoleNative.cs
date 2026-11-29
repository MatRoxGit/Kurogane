using System.Runtime.InteropServices;

namespace Kurogane.Native;

/// <summary>
/// La fenêtre de console, quand il y en a une de trop.
///
/// Kurogane est une application console : ses commandes écrivent dans un
/// terminal, et c'est voulu. Mais trois d'entre elles ouvrent une fenêtre
/// — l'explorateur, la barre, le bureau — et quand le shell les lance
/// lui-même, Windows crée une console pour rien. Un double-clic sur un
/// dossier affichait donc un terminal noir à côté de l'explorateur.
///
/// La distinction qui compte : avons-nous <b>hérité</b> d'une console ou
/// nous en a-t-on <b>créé</b> une ? Masquer dans le premier cas ferait
/// disparaître le terminal de l'utilisateur sous ses yeux. Masquer dans le
/// second ne retire que ce que personne n'a demandé.
///
/// <c>GetConsoleProcessList</c> répond sans ambiguïté : un seul processus
/// attaché, la console est à nous seuls et vient d'être créée pour nous.
/// Plusieurs, elle appartient au terminal qui nous a lancés.
/// </summary>
internal static class ConsoleNative
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("kernel32.dll")]
    private static extern uint GetConsoleProcessList(uint[] processus, uint nombre);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr fenetre, int commande);

    private const int Masquer = 0;   // SW_HIDE

    /// <summary>
    /// Masque la console si elle a été créée pour nous. Ne touche à rien
    /// si elle appartient à un terminal existant.
    /// </summary>
    internal static void MasquerSiSeule()
    {
        try
        {
            IntPtr console = GetConsoleWindow();
            if (console == IntPtr.Zero) return;

            var attaches = new uint[4];
            uint nombre = GetConsoleProcessList(attaches, (uint)attaches.Length);

            // Zéro signale un échec, pas une absence : dans le doute on
            // laisse la console tranquille. Faire disparaître le terminal
            // de quelqu'un serait pire que d'en laisser un de trop.
            if (nombre != 1) return;

            ShowWindow(console, Masquer);
        }
        catch (Exception)
        {
            // Pas de console, ou API indisponible : rien à masquer.
        }
    }
}
