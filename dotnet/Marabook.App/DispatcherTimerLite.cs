using System;

namespace Marabook.App
{
    /// <summary>Un minuteur d'une seule fois, pour qu'un aperçu attende que le
    /// réglage se pose (les curseurs des Préférences). Rangé ici depuis que les
    /// outils PDF de l'Atelier, où il était né, sont partis dans le DLC
    /// « Toolbox » (24/12/2026).</summary>
    internal sealed class DispatcherTimerLite
    {
        private Avalonia.Threading.DispatcherTimer _timer;

        public static DispatcherTimerLite After(int milliseconds, Action action)
        {
            var lite = new DispatcherTimerLite();
            lite._timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            lite._timer.Tick += delegate { lite._timer.Stop(); action(); };
            lite._timer.Start();
            return lite;
        }

        public void Stop() { _timer.Stop(); }
    }
}
