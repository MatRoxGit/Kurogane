using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Kurogane.Native;

namespace Kurogane.Installation;

/// <summary>
/// Demander à une pièce de se fermer, proprement.
///
/// <c>Process.CloseMainWindow</c> ne suffit pas, et le journal du
/// 18 décembre l'a montré sans ambiguïté : les deux pièces ont dû être
/// tuées. Elles portent <c>WS_EX_TOOLWINDOW</c> — un bureau et une barre
/// n'ont rien à faire dans le sélecteur de fenêtres — et .NET ne les
/// reconnaît alors pas comme « fenêtre principale ».
///
/// La conséquence n'était pas cosmétique : tuée, la barre ne rend pas
/// celle de Windows, et la couche bureau ne réveille pas la vue des
/// icônes. Une désinstallation laissait donc un bureau sans barre des
/// tâches.
///
/// On s'adresse donc aux fenêtres elles-mêmes. <c>PostMessage</c> et non
/// <c>SendMessage</c> : l'appel rend la main tout de suite, la pièce fait
/// son ménage à son rythme, et un gel de sa part ne bloque pas
/// l'installateur.
/// </summary>
internal static class ArretNative
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(WindowNative.EnumWindowProc rappel,
                                           IntPtr param);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr fenetre, uint message,
                                           IntPtr wparam, IntPtr lparam);

    private const uint WM_CLOSE = 0x0010;

    /// <summary>
    /// Demande la fermeture de toutes les fenêtres de premier plan de ce
    /// processus. Retourne le nombre de demandes envoyées.
    /// </summary>
    internal static int Fermer(int processus)
    {
        var fenetres = new List<IntPtr>();

        EnumWindows((fenetre, _) =>
        {
            WindowNative.GetWindowThreadProcessId(fenetre, out uint proprietaire);

            if (proprietaire == (uint)processus) fenetres.Add(fenetre);

            return true;
        }, IntPtr.Zero);

        int envoyees = 0;

        foreach (IntPtr fenetre in fenetres)
            if (PostMessage(fenetre, WM_CLOSE, IntPtr.Zero, IntPtr.Zero))
                envoyees++;

        return envoyees;
    }
}
