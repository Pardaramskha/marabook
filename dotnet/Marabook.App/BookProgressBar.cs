using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Marabook.Model;

namespace Marabook.App
{
    /// <summary>La barre d'objectif à deux teintes du batch 32 — warn pour
    /// ce qui est présent, ok pour ce qui est terminé — sortie de
    /// l'inspecteur pour servir aussi à l'Accueil (batch 41). Un libellé,
    /// une piste ; les quatre colonnes restent visibles pour les sondes.</summary>
    public class BookProgressBar : StackPanel
    {
        public readonly TextBlock Label;
        public readonly ColumnDefinition Present, Rest, Done, Undone;

        // — Le reflet des terminés.
        private const double ShineWidth = 42;
        private const double SweepMs = 950, PauseMs = 3400;
        private Border _doneBar;
        private Rectangle _shine;
        private readonly TranslateTransform _shineMove = new TranslateTransform();
        private DispatcherTimer _shineTimer;
        private bool _sweeping;
        private System.DateTime _sweepStart;
        private double _lastDone = -1;

        private void StartShine()
        {
            if (_shineTimer != null) return;
            _shineTimer = new DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(900) };
            _shineTimer.Tick += delegate { ShineTick(); };
            _shineTimer.Start();
        }

        private void StopShine()
        {
            if (_shineTimer == null) return;
            _shineTimer.Stop();
            _shineTimer = null;
            _sweeping = false;
            _shine.IsVisible = false;
        }

        /// <summary>Entre deux reflets, le minuteur dort (un battement toutes les 3,4 s) ; pendant le passage,
        /// il bat à chaque image. Rien ne bouge animations coupées, barre cachée ou sans chapitre terminé.</summary>
        private void ShineTick()
        {
            if (_shineTimer == null) return;
            if (!_sweeping)
            {
                _shineTimer.Interval = System.TimeSpan.FromMilliseconds(PauseMs);
                if (!Settings.AppSettings.Animations || !IsEffectivelyVisible || _doneBar.Bounds.Width < 6) return;
                _sweeping = true;
                _sweepStart = System.DateTime.UtcNow;
                _shineTimer.Interval = System.TimeSpan.FromMilliseconds(16);
            }
            var t = (System.DateTime.UtcNow - _sweepStart).TotalMilliseconds / SweepMs;
            if (t >= 1)
            {
                _sweeping = false;
                _shine.IsVisible = false;
                _shineTimer.Interval = System.TimeSpan.FromMilliseconds(PauseMs);
                return;
            }
            PlaceShine(t);
        }

        /// <summary>Le reflet à cette part (0 à 1) de sa traversée, d’un bord à l’autre de la part terminée.</summary>
        private void PlaceShine(double t)
        {
            var eased = t * t * (3 - 2 * t);
            _shineMove.X = -ShineWidth + eased * (_doneBar.Bounds.Width + ShineWidth);
            _shine.IsVisible = true;
        }

        // — Sonde.
        internal Border DoneBarForProbe { get { return _doneBar; } }
        internal Rectangle ShineForProbe { get { return _shine; } }
        internal double ShineXForProbe { get { return _shineMove.X; } }
        internal void PlaceShineForProbe(double t) { PlaceShine(t); }
        internal bool ShineRunsForProbe { get { return _shineTimer != null; } }

        public BookProgressBar()
        {
            Label = new TextBlock
            {
                Foreground = Chrome.SoftText,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };
            Children.Add(Label);
            var track = new Grid { Height = 8, Margin = new Thickness(0, 5, 0, 0) };
            Present = new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) };
            Rest = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            track.ColumnDefinitions.Add(Present);
            track.ColumnDefinitions.Add(Rest);
            var trackBg = new Border
            {
                Background = Chrome.Border,
                CornerRadius = new CornerRadius(4)
            };
            Grid.SetColumnSpan(trackBg, 2);
            track.Children.Add(trackBg);
            var presentGrid = new Grid();
            Done = new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) };
            Undone = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            presentGrid.ColumnDefinitions.Add(Done);
            presentGrid.ColumnDefinitions.Add(Undone);
            var presentBar = new Border
            {
                Background = Chrome.Warn, // warn : présents
                CornerRadius = new CornerRadius(4),
                Child = presentGrid
            };
            var doneBar = new Border
            {
                Background = Chrome.Ok, // ok : terminés
                CornerRadius = new CornerRadius(4)
            };
            Grid.SetColumn(doneBar, 0);
            presentGrid.Children.Add(doneBar);
            // LE RELIEF ET LE REFLET DES TERMINÉS (01/12/2026, Rémi, sous « Gardien du Feu ») : la part terminée,
            // posée sur celle des présents, s’en distinguait mal. Elle prend du relief — un liseré clair en haut,
            // une ombre portée sur ce qui la suit — et un reflet la traverse de temps en temps.
            _doneBar = doneBar;
            doneBar.BoxShadow = BoxShadows.Parse("inset 0 1 0 0 #70FFFFFF, 2 0 4 0 #80000000");
            var glint = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative) };
            glint.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0));
            glint.GradientStops.Add(new GradientStop(Color.FromArgb(215, 255, 255, 255), 0.5));
            glint.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
            _shine = new Rectangle
            {
                Width = ShineWidth, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false, IsVisible = false,
                Fill = glint, RenderTransform = _shineMove, Tag = "meter-shine"
            };
            // Le reflet est rogné aux coins de la part terminée ; l’ombre, elle, ne l’est pas (hôte à part).
            doneBar.Child = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = _shine };
            AttachedToVisualTree += delegate { StartShine(); };
            DetachedFromVisualTree += delegate { StopShine(); };
            Grid.SetColumn(presentBar, 0);
            track.Children.Add(presentBar);
            // Le dégradé fixe des barres (skins « Museum », 25/11) : les deux parts partent du bord gauche de la piste.
            Skin.Meter(presentBar, track, delegate { return Chrome.Warn.Color; });
            Skin.Meter(doneBar, track, delegate { return Chrome.Ok.Color; });
            Children.Add(track);
        }

        /// <summary>Le libellé du batch 32 pour un livre.</summary>
        public static string Describe(BookProgress progress)
        {
            var culture = CultureInfo.CurrentCulture;
            return "Objectif : " + progress.Present.ToString("N0", culture)
                + " / " + progress.Goal.ToString("N0", culture) + " chapitres"
                + " — " + progress.Done.ToString("N0", culture)
                + (progress.Done > 1 ? " terminés" : " terminé")
                + (progress.Done >= progress.Goal ? " — atteint !" : "");
        }

        public void Show(BookProgress progress, string noGoalText)
        {
            if (!progress.HasGoal)
            {
                ShowRatio(noGoalText, 0, 0);
                return;
            }
            ShowRatio(Describe(progress), progress.PresentRatio, progress.DoneRatio);
        }

        /// <summary>present et done sont des parts de l'objectif (0–1) ; la
        /// part verte est la part terminée DE l'orange.</summary>
        public void ShowRatio(string label, double present, double done)
        {
            Label.Text = label;
            if (present < 0) present = 0;
            if (present > 1) present = 1;
            if (done < 0) done = 0;
            if (done > present) done = present;
            Present.Width = new GridLength(present, GridUnitType.Star);
            Rest.Width = new GridLength(1 - present, GridUnitType.Star);
            var doneShare = present <= 0 ? 0 : done / present;
            // Un chapitre de plus terminé : le reflet passe sans attendre son tour.
            if (_lastDone >= 0 && done > _lastDone + 0.0001 && _shineTimer != null && !_sweeping)
                _shineTimer.Interval = System.TimeSpan.FromMilliseconds(250);
            _lastDone = done;
            Done.Width = new GridLength(doneShare, GridUnitType.Star);
            Undone.Width = new GridLength(1 - doneShare, GridUnitType.Star);
        }
    }
}
