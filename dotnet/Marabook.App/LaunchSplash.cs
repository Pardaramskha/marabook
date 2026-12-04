using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Animations;
using Avalonia.Threading;

namespace Marabook.App
{
    /// <summary>LA FENÊTRE DE LANCEMENT (2.0.0, 04/12/2026, Rémi) : l'image assets/marabook-loader.png, petite,
    /// au milieu de l'écran, un anneau qui tourne dans son coin bas droit — à la façon des écrans de
    /// lancement d'Adobe. Elle paraît dès que l'application peut dessiner, AVANT que la fenêtre principale
    /// ne soit bâtie, et couvre deux attentes : la construction de cette fenêtre, et la question posée à
    /// GitHub (« une mise à jour ? »), partie au même instant sur un fil de fond. Elle se retire quand la
    /// fenêtre est prête ET que GitHub a répondu — au plus tard <see cref="CapMs"/> ms après son
    /// apparition (pas de réseau, réseau lent), jamais avant <see cref="FloorMs"/> ms (elle ne clignote pas).
    ///
    /// L'anneau tourne par une animation de COMPOSITION : elle vit sur le fil du rendu, donc il tourne
    /// aussi pendant que le fil d'interface bâtit la fenêtre principale (un minuteur s'y figerait).
    ///
    /// Jamais pour une sonde, une capture ou un diagnostic (lancements sans écran), ni pour un fichier de
    /// relecture. Le code « dev-launcher » de la palette Ctrl+, la remontre, l'application ouverte
    /// (mise au point) : un clic, Échap ou quelques secondes la referment.</summary>
    public sealed class LaunchSplash : Window
    {
        /// <summary>La taille à l'écran : l'image (885 × 700) à 60 % — nette sur un écran à 150 %.</summary>
        public const double ShownWidth = 531, ShownHeight = 420;
        public const int FloorMs = 1000, CapMs = 7000, PreviewMs = 6000;
        private const double RingSize = 26, RingStroke = 3, RingMargin = 20;
        private static readonly Color Ink = Color.FromRgb(0x1A, 0x18, 0x15);   // l'encre du titre de l'image
        private static readonly Color Paper = Color.FromRgb(0xE9, 0xDF, 0xCB); // son papier, sous l'image tant qu'elle se décode

        private readonly Path _arc;
        private readonly Stopwatch _shown = new Stopwatch();
        private DispatcherTimer _fallbackTurn; // sans composition (rendu logiciel d'une sonde) : un minuteur
        private bool _closing, _closed; // _closed : fermée d'elle-même ou par Alt+F4 avant la relève

        /// <summary>Vrai pour un lancement qui montre la fenêtre de lancement.</summary>
        public static bool Wanted(Launch launch)
        {
            return launch != null && !launch.Unattended && launch.BetaPath == null;
        }

        public LaunchSplash() : this(false) { }

        public LaunchSplash(bool preview)
        {
            Title = Marabook.Model.AppInfo.Name;
            Width = ShownWidth;
            Height = ShownHeight;
            CanResize = false;
            SystemDecorations = SystemDecorations.None;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = !preview;
            ShowActivated = true;
            Background = new SolidColorBrush(Paper);
            Tag = "launch-splash";

            var root = new Grid { Width = ShownWidth, Height = ShownHeight, ClipToBounds = true };
            var picture = Picture();
            if (picture != null)
            {
                var image = new Image { Source = picture, Stretch = Stretch.UniformToFill, Tag = "launch-picture" };
                RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
                root.Children.Add(image);
            }
            // L'anneau, en bas à droite : une piste pâle, un arc d'encre de trois quarts de tour.
            var ring = new Grid
            {
                Width = RingSize,
                Height = RingSize,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, RingMargin, RingMargin),
                IsHitTestVisible = false,
                Tag = "launch-ring"
            };
            ring.Children.Add(new Ellipse
            {
                Stroke = new SolidColorBrush(Ink, 0.16),
                StrokeThickness = RingStroke,
                Margin = new Thickness(RingStroke / 2)
            });
            _arc = new Path
            {
                Width = RingSize,
                Height = RingSize,
                Stroke = new SolidColorBrush(Ink),
                StrokeThickness = RingStroke,
                StrokeLineCap = PenLineCap.Round,
                Data = Arc()
            };
            ring.Children.Add(_arc);
            root.Children.Add(ring);
            // Un filet d'encre autour : sans bordure de fenêtre, le papier clair se perdrait sur un bureau clair.
            root.Children.Add(new Border { BorderBrush = new SolidColorBrush(Ink, 0.35), BorderThickness = new Thickness(1), IsHitTestVisible = false });
            Content = root;

            _arc.AttachedToVisualTree += delegate { Spin(); };
            Opened += delegate { _shown.Restart(); };
            Closed += delegate { _closed = true; if (_fallbackTurn != null) _fallbackTurn.Stop(); };
            if (preview)
            {
                PointerPressed += delegate { Close(); };
                KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
                Opened += delegate
                {
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(PreviewMs) };
                    timer.Tick += delegate { timer.Stop(); if (IsVisible) Close(); };
                    timer.Start();
                };
            }
        }

        /// <summary>L'image embarquée (null si elle manque : le papier nu, l'anneau quand même).</summary>
        private static Bitmap Picture()
        {
            try
            {
                using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("lancement/marabook-loader.png"))
                    return stream == null ? null : new Bitmap(stream);
            }
            catch { return null; }
        }

        /// <summary>Trois quarts de cercle, du haut vers la gauche : le quart manquant fait lire la rotation.</summary>
        private static Geometry Arc()
        {
            var radius = (RingSize - RingStroke) / 2;
            var center = RingSize / 2;
            var figure = new PathFigure { StartPoint = new Point(center, center - radius), IsClosed = false };
            figure.Segments.Add(new ArcSegment
            {
                Point = new Point(center - radius, center),
                Size = new Size(radius, radius),
                IsLargeArc = true,
                SweepDirection = SweepDirection.Clockwise
            });
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            return geometry;
        }

        /// <summary>La rotation, confiée au compositeur (fil du rendu) ; à défaut, un minuteur.</summary>
        private void Spin()
        {
            try
            {
                var visual = ElementComposition.GetElementVisual(_arc);
                if (visual == null) throw new InvalidOperationException("pas de visuel de composition");
                var animation = visual.Compositor.CreateScalarKeyFrameAnimation();
                animation.Target = "RotationAngle";
                animation.InsertKeyFrame(0f, 0f, new LinearEasing());
                animation.InsertKeyFrame(1f, (float)(2 * Math.PI), new LinearEasing());
                animation.Duration = TimeSpan.FromMilliseconds(900);
                animation.IterationBehavior = AnimationIterationBehavior.Forever;
                visual.CenterPoint = new Vector3D(RingSize / 2, RingSize / 2, 0);
                visual.StartAnimation("RotationAngle", animation);
                SpinsOnRenderThread = true;
            }
            catch (Exception)
            {
                var turn = new RotateTransform();
                _arc.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
                _arc.RenderTransform = turn;
                _fallbackTurn = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
                _fallbackTurn.Tick += delegate { turn.Angle = (turn.Angle + 360.0 * 16 / 900) % 360; };
                _fallbackTurn.Start();
            }
        }

        /// <summary>Sonde : l'anneau tourne sur le fil du rendu (pas par le minuteur de repli).</summary>
        internal bool SpinsOnRenderThread { get; private set; }

        /// <summary>Appelle « then » une fois la fenêtre de lancement DESSINÉE : le travail lourd qui suit
        /// (bâtir la fenêtre principale) fige le fil d'interface — l'image doit déjà être à l'écran et
        /// l'animation de l'anneau remise au compositeur.</summary>
        public void WhenPainted(Action then)
        {
            EventHandler opened = null;
            opened = delegate
            {
                Opened -= opened;
                var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(60) };
                timer.Tick += delegate { timer.Stop(); then(); };
                timer.Start();
            };
            Opened += opened;
        }

        /// <summary>Passe la main à la fenêtre principale, déjà bâtie : elle se montre quand « ready »
        /// est rempli (GitHub a répondu) ou que le plafond est atteint, et pas avant le plancher ; la
        /// fenêtre de lancement se ferme dès qu'elle est à l'écran. ready null : rien à attendre.</summary>
        public void HandOver(Window main, Task ready)
        {
            var poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
            poll.Tick += delegate
            {
                var elapsed = _shown.ElapsedMilliseconds;
                if (elapsed < FloorMs) return;
                if (ready != null && !ready.IsCompleted && elapsed < CapMs) return;
                poll.Stop();
                Leave(main);
            };
            poll.Start();
        }

        private void Leave(Window main)
        {
            if (_closing) return;
            _closing = true;
            EventHandler opened = null;
            opened = delegate
            {
                main.Opened -= opened;
                // Un souffle : la fenêtre principale a son premier dessin avant que l'image ne parte.
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                timer.Tick += delegate { timer.Stop(); if (!_closed) Close(); main.Activate(); };
                timer.Start();
            };
            main.Opened += opened;
            try { main.Show(); }
            catch { if (!_closed) Close(); throw; }
        }

        /// <summary>« dev-launcher » : la fenêtre de lancement remontrée par-dessus l'application.</summary>
        public static LaunchSplash Preview(Window owner)
        {
            var splash = new LaunchSplash(true);
            if (owner != null) splash.Show(owner); else splash.Show();
            return splash;
        }
    }
}
