using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Marabook.Model;
using Marabook.Settings;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>LA FENÊTRE D'AIDE (2.0.0, 21/12/2026, Rémi) : elle remplace la visite guidée. Une
    /// image en tête (capture, ou animation : plusieurs captures qui s'enchaînent, ou un .gif), le
    /// titre de l'étape, son texte, et en pied Fermer / Précédent / Suivant. Elle sert au tutoriel
    /// général (qui commence par le choix du niveau), à l'aide d'une page (F1) et au Centre d'aide.
    /// Elle porte l'habit de tous les dialogues (ModalChrome) : la fenêtre d'où elle vient est voilée et,
    /// en plus, floutée ; elle reste centrée sur elle quand sa hauteur change d'une étape à l'autre.</summary>
    public sealed class HelpWindow : Window
    {
        public const double FixedWidth = 820;

        /// <summary>La fenêtre se ferme : vrai si l'on est allé au bout (« Terminer »).</summary>
        public event Action<bool> Finished;

        private readonly TextBlock _title;
        private string _heading = "";
        private readonly StackPanel _texts, _items, _dots, _levels;
        private readonly Border _picture;
        private readonly Image _image;
        private readonly Button _previous, _next;
        private readonly ScrollViewer _scroll;
        private readonly DispatcherTimer _clock = new DispatcherTimer();
        private List<HelpStep> _steps = new List<HelpStep>();
        private HelpMedia _media;
        private int _index, _frame;
        private bool _completed, _asking;
        private Action<int> _levelChosen;

        public HelpWindow()
        {
            Title = "Aide";
            Width = FixedWidth;
            SizeToContent = SizeToContent.Height;
            CanResize = false;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Chrome.RaisedBg;
            var column = new DockPanel();

            // — Le pied : Fermer à gauche, les points d'étape au milieu, Précédent et Suivant à droite.
            var foot = new Grid { Margin = new Thickness(20, 10, 20, 16), ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            var close = Buttons.Text("Fermer", "Fermer cette fenêtre d'aide — Échap", Buttons.Bar, Buttons.Look.Outline);
            close.Click += delegate { Close(); };
            foot.Children.Add(close);
            _dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_dots, 1);
            foot.Children.Add(_dots);
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            _previous = Buttons.Text("(⌫) Précédent", "L'étape précédente — Retour arrière", Buttons.Bar, Buttons.Look.Outline);
            _previous.Click += delegate { Go(-1); };
            _next = Buttons.Text("Suivant (↵)", "L'étape suivante — Entrée", Buttons.Bar, Buttons.Look.Primary);
            _next.MinWidth = 110;
            _next.Margin = new Thickness(8, 0, 0, 0);
            _next.Click += delegate { Go(+1); };
            right.Children.Add(_previous);
            right.Children.Add(_next);
            Grid.SetColumn(right, 2);
            foot.Children.Add(right);
            DockPanel.SetDock(foot, Dock.Bottom);
            column.Children.Add(foot);

            // — Le corps : l'image, le titre, le texte, les blocs de raccourcis ; ou le choix du niveau.
            _image = new Image { Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapInterpolationMode(_image, BitmapInterpolationMode.HighQuality);
            _picture = new Border
            {
                Background = Chrome.BarBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 0, 14),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = _image,
                IsVisible = false
            };
            _title = new TextBlock { Foreground = Chrome.Ink, FontSize = 17, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            _texts = new StackPanel { Spacing = 8 };
            _items = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Spacing = 6 };
            _levels = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 6), IsVisible = false };
            var body = new StackPanel();
            body.Children.Add(_picture);
            body.Children.Add(_title);
            body.Children.Add(_texts);
            body.Children.Add(_items);
            body.Children.Add(_levels);
            _scroll = new ScrollViewer
            {
                Content = new Border { Child = body, Padding = new Thickness(20, 16, 20, 4) },
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            column.Children.Add(_scroll);
            Content = column; // le cadre, la barre de titre, la croix et le voile sont ceux de tous les dialogues (ModalChrome)

            _clock.Tick += delegate { NextFrame(); };
            Opened += delegate { FitToScreen(); Backdrop(true); Center(); };
            // Elle change de hauteur d'une étape à l'autre : elle reste au milieu de sa fenêtre mère (21/12, Rémi).
            PropertyChanged += delegate(object sender, AvaloniaPropertyChangedEventArgs e) { if (e.Property == BoundsProperty && IsVisible) Center(); };
            Closed += delegate
            {
                _clock.Stop();
                Backdrop(false);
                DropMedia();
                var h = Finished; if (h != null) h(_completed);
            };

            // Entrée avance, Retour arrière recule — en tunnel, avant le bouton qui aurait le focus.
            AddHandler(InputElement.KeyDownEvent, new EventHandler<KeyEventArgs>(delegate(object sender, KeyEventArgs e)
            {
                if (_asking) { if (e.Key == Key.Escape) { Close(); e.Handled = true; } return; }
                if (e.Key == Key.Enter || e.Key == Key.Return || e.Key == Key.Right || e.Key == Key.PageDown) { Go(+1); e.Handled = true; }
                else if (e.Key == Key.Back || e.Key == Key.Left || e.Key == Key.PageUp) { Go(-1); e.Handled = true; }
                else if (e.Key == Key.Escape || e.Key == Key.F1) { Close(); e.Handled = true; }
            }), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        }

        /// <summary>Toujours au centre de la fenêtre d'où elle vient (de l'écran, sans elle).</summary>
        private void Center()
        {
            var owner = Owner as Window;
            var scale = DesktopScaling;
            var size = PixelSize.FromSize(Bounds.Size, scale);
            if (size.Width < 2 || size.Height < 2) return;
            PixelRect area;
            if (owner != null && owner.IsVisible && owner.WindowState != WindowState.Minimized)
                area = new PixelRect(owner.Position, PixelSize.FromSize(owner.Bounds.Size, owner.DesktopScaling));
            else
            {
                var screen = Screens == null ? null : (Screens.ScreenFromWindow(this) ?? Screens.Primary);
                if (screen == null) return;
                area = screen.WorkingArea;
            }
            var target = new PixelPoint(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2);
            // Jamais au-dessus du bord de l'écran : la barre de titre reste attrapable.
            var on = Screens == null ? null : (Screens.ScreenFromWindow(this) ?? Screens.Primary);
            if (on != null && target.Y < on.WorkingArea.Y) target = new PixelPoint(target.X, on.WorkingArea.Y);
            if (target != Position) Position = target;
        }

        private Visual _blurred;

        /// <summary>LE FOND (21/12, Rémi) : tant que l'aide est ouverte, la fenêtre d'où elle vient est
        /// assombrie (le voile de tous les dialogues) ET floutée, pour que l'aide ressorte. Sous un skin
        /// de verre, le flou du skin est déjà posé : on n'y touche pas.</summary>
        private void Backdrop(bool on)
        {
            if (!on)
            {
                if (_blurred != null && _blurred.Effect is BlurEffect && ((BlurEffect)_blurred.Effect).Radius == BackdropBlur) _blurred.Effect = null;
                _blurred = null;
                return;
            }
            var owner = Owner as Window;
            var content = owner == null ? null : owner.Content as Visual;
            if (content == null || content.Effect != null) return;
            content.Effect = new BlurEffect { Radius = BackdropBlur };
            _blurred = content;
        }

        public const double BackdropBlur = 7;

        /// <summary>L'image ne dépasse jamais ce que l'écran laisse : la fenêtre tient en hauteur.</summary>
        private void FitToScreen()
        {
            var screen = Screens == null ? null : (Screens.ScreenFromWindow(this) ?? Screens.Primary);
            var available = screen == null ? 900 : screen.WorkingArea.Height / Math.Max(0.5, screen.Scaling);
            _image.MaxHeight = Math.Max(180, Math.Min(440, available - 400));
            _scroll.MaxHeight = Math.Max(300, available - 190);
        }

        /// <summary>Le tutoriel général commence ici : « quel niveau voulez-vous voir ? » — les trois
        /// difficultés, jamais « Moi-même » (un tutoriel à la carte n'aurait pas de sens).</summary>
        public void AskLevel(int preselected, Action<int> chosen)
        {
            _asking = true;
            _levelChosen = chosen;
            _heading = "Le tutoriel général";
            Title = _heading + " — choisissez d'abord votre niveau";
            _picture.IsVisible = false;
            _title.Text = "Quel tutoriel voulez-vous voir ?";
            _texts.Children.Clear();
            _texts.Children.Add(Paragraph("Chaque niveau montre ses propres sections : inutile de vous encombrer de fenêtres que vous ne croiserez jamais. Vous pourrez relancer le tutoriel à un autre niveau depuis le **Centre d'aide**."));
            _items.IsVisible = false;
            _levels.Children.Clear();
            _levels.IsVisible = true;
            var level = 0;
            foreach (var profile in Profiles.All)
            {
                if (profile.Key == Profiles.Custom) continue;
                level++;
                var mine = level;
                Color banner;
                if (!Color.TryParse(profile.Color ?? "", out banner)) banner = Colors.Gray;
                var tile = new StackPanel { Width = 212 };
                tile.Children.Add(new Border
                {
                    Background = new SolidColorBrush(banner),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(8, 3, 8, 3),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new TextBlock { Text = (profile.Difficulty ?? "").ToUpperInvariant(), Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeight.Bold }
                });
                tile.Children.Add(new TextBlock { Text = profile.Name, Foreground = Chrome.Ink, FontSize = 16, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 8, 0, 4) });
                tile.Children.Add(new TextBlock { Text = profile.Help, Foreground = Chrome.SoftText, FontSize = 12.5, LineHeight = 18, TextWrapping = TextWrapping.Wrap });
                var button = new Button
                {
                    Content = tile,
                    Padding = new Thickness(14),
                    Background = Chrome.BarBg,
                    BorderBrush = level == preselected ? new SolidColorBrush(banner) : Chrome.Border,
                    BorderThickness = new Thickness(level == preselected ? 2 : 1),
                    CornerRadius = new CornerRadius(10),
                    VerticalAlignment = VerticalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Top,
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Tag = "help-level-" + level
                };
                ToolTip.SetTip(button, "Voir le tutoriel général au niveau " + profile.Name + (level == preselected ? " (votre niveau actuel)" : ""));
                button.Click += delegate { ChooseLevel(mine); };
                _levels.Children.Add(button);
            }
            _dots.Children.Clear();
            _previous.IsVisible = false;
            _next.IsVisible = false;
        }

        private void ChooseLevel(int level)
        {
            if (!_asking) return;
            _asking = false;
            _levels.IsVisible = false;
            _previous.IsVisible = true;
            _next.IsVisible = true;
            var chosen = _levelChosen;
            _levelChosen = null;
            if (chosen != null) chosen(level);
        }

        /// <summary>Montre ces étapes, à partir de la première — ou de « start » (l'étape d'un outil de l'Atelier, 25/12).</summary>
        public void ShowSteps(string heading, IList<HelpStep> steps, int start = 0)
        {
            _asking = false;
            _levels.IsVisible = false;
            _previous.IsVisible = true;
            _next.IsVisible = true;
            _heading = heading ?? "";
            _steps = new List<HelpStep>(steps ?? new HelpStep[0]);
            _index = start > 0 && start < _steps.Count ? start : 0;
            Present();
        }

        private void Go(int direction)
        {
            if (_asking || _steps.Count == 0) return;
            if (direction > 0 && _index >= _steps.Count - 1) { _completed = true; Close(); return; }
            if (direction < 0 && _index == 0) return;
            _index += direction;
            Present();
        }

        private void Present()
        {
            if (_steps.Count == 0) return;
            var step = _steps[_index];
            Title = _steps.Count == 1 ? _heading : _heading + " — étape " + (_index + 1) + " sur " + _steps.Count;
            _title.Text = step.Title;
            _texts.Children.Clear();
            foreach (var paragraph in step.Paragraphs) _texts.Children.Add(Paragraph(paragraph));
            _items.Children.Clear();
            _items.IsVisible = step.Items.Count > 0;
            foreach (var item in step.Items)
            {
                // « Ctrl+K : Insérer un lien » → le raccourci en gras, le texte dessous.
                var cut = item.IndexOf(" : ", StringComparison.Ordinal);
                var key = cut > 0 ? item.Substring(0, cut).Trim() : item.Trim();
                var rest = cut > 0 ? item.Substring(cut + 3).Trim() : "";
                var block = new StackPanel();
                block.Children.Add(new TextBlock { Text = Keys(key), FontWeight = FontWeight.Bold, Foreground = Chrome.Ink, FontSize = 13 });
                if (rest.Length > 0) block.Children.Add(new TextBlock { Text = rest, Foreground = Chrome.SoftText, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
                _items.Children.Add(new Border
                {
                    Background = Chrome.BarBg,
                    BorderBrush = Chrome.Border,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 6, 10, 6),
                    Child = block
                });
            }
            // Les raccourcis se rangent sur deux colonnes : la liste de fin du tutoriel tient à l'écran.
            if (step.Items.Count > 4)
            {
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
                var blocks = new List<Control>();
                foreach (var child in _items.Children) blocks.Add(child);
                _items.Children.Clear();
                var rows = (blocks.Count + 1) / 2;
                for (var r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                for (var i = 0; i < blocks.Count; i++)
                {
                    blocks[i].Margin = new Thickness(0, 0, 0, 6);
                    Grid.SetRow(blocks[i], i % rows);
                    Grid.SetColumn(blocks[i], i < rows ? 0 : 2);
                    grid.Children.Add(blocks[i]);
                }
                _items.Children.Add(grid);
            }
            LoadMedia(step);
            _dots.Children.Clear();
            if (_steps.Count > 1 && _steps.Count <= 24)
                for (var i = 0; i < _steps.Count; i++)
                    _dots.Children.Add(new Border { Width = i == _index ? 16 : 7, Height = 7, CornerRadius = new CornerRadius(3.5), Background = i == _index ? Chrome.Accent : Chrome.BorderStrong });
            var last = _index == _steps.Count - 1;
            _previous.IsEnabled = _index > 0;
            _next.Content = last ? "Terminer (↵)" : "Suivant (↵)";
            ToolTip.SetTip(_next, last ? "Fermer l'aide — Entrée" : "L'étape suivante — Entrée");
            _scroll.Offset = new Vector(0, 0);
        }

        private void DropMedia()
        {
            _image.Source = null;
            if (_media != null) _media.Dispose();
            _media = null;
        }

        private void LoadMedia(HelpStep step)
        {
            _clock.Stop();
            DropMedia();
            _frame = 0;
            var paths = new List<string>();
            foreach (var image in step.Images)
            {
                var path = MainWindow.HelpImagePath(image.File); // celle de Marabook, ou celle d'un DLC
                if (path != null) paths.Add(path);
            }
            _media = HelpMedia.Load(paths);
            _picture.IsVisible = _media != null;
            if (_media == null) return;
            _image.Source = _media.Frames[0];
            if (_media.Frames.Count > 1)
            {
                _clock.Interval = TimeSpan.FromMilliseconds(_media.Durations[0]);
                _clock.Start();
            }
        }

        private void NextFrame()
        {
            if (_media == null || _media.Frames.Count < 2) { _clock.Stop(); return; }
            _frame = (_frame + 1) % _media.Frames.Count;
            _image.Source = _media.Frames[_frame];
            _clock.Interval = TimeSpan.FromMilliseconds(_media.Durations[_frame]);
        }

        private static TextBlock Paragraph(string markdown)
        {
            return new TextBlock { Foreground = Chrome.Ink, FontSize = 13.5, LineHeight = 21, TextWrapping = TextWrapping.Wrap, Inlines = Inlines(markdown ?? "") };
        }

        /// <summary>Sur Mac, les raccourcis écrits « Ctrl+ » se lisent « Cmd+ ».</summary>
        public static string Keys(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Replace("Ctrl/Cmd+", "Ctrl+");
            return RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? text.Replace("Ctrl+", "Cmd+").Replace("ctrl+", "Cmd+") : text;
        }

        /// <summary>Le Markdown léger de Rémi : **gras**, *italique*, `touche`, le reste tel quel.</summary>
        public static InlineCollection Inlines(string markdown)
        {
            var inlines = new InlineCollection();
            var text = markdown.Replace("\\n", "\n");
            var pattern = new Regex(@"\*\*(.+?)\*\*|\*(.+?)\*|`(.+?)`", RegexOptions.Singleline);
            var at = 0;
            foreach (Match match in pattern.Matches(text))
            {
                if (match.Index > at) inlines.Add(new Run(text.Substring(at, match.Index - at)));
                if (match.Groups[1].Success) inlines.Add(new Run(match.Groups[1].Value) { FontWeight = FontWeight.Bold });
                else if (match.Groups[2].Success) inlines.Add(new Run(match.Groups[2].Value) { FontStyle = FontStyle.Italic, Foreground = Chrome.SoftText });
                else inlines.Add(new Run("\u2009" + Keys(match.Groups[3].Value) + "\u2009") { FontWeight = FontWeight.Bold, Background = Chrome.BarBg, Foreground = Chrome.Ink });
                at = match.Index + match.Length;
            }
            if (at < text.Length) inlines.Add(new Run(text.Substring(at)));
            return inlines;
        }

        // — Sonde.
        internal string HeadingForProbe { get { return _heading; } }
        internal bool BackdropForProbe { get { return _blurred != null && _blurred.Effect is BlurEffect; } }
        internal string StepTitleForProbe { get { return _title.Text; } }
        internal string NextLabelForProbe { get { return _next.Content as string; } }
        internal bool PreviousEnabledForProbe { get { return _previous.IsEnabled; } }
        internal bool AskingForProbe { get { return _asking; } }
        internal int StepCountForProbe { get { return _steps.Count; } }
        internal int IndexForProbe { get { return _index; } }
        internal bool PictureShownForProbe { get { return _picture.IsVisible && _image.Source != null; } }
        internal int FrameCountForProbe { get { return _media == null ? 0 : _media.Frames.Count; } }
        internal int LevelTilesForProbe { get { return _levels.IsVisible ? _levels.Children.Count : 0; } }
        internal int ItemBlocksForProbe { get { var n = 0; foreach (var step in _steps) n = Math.Max(n, step.Items.Count); return n; } }
        internal void ChooseLevelForProbe(int level) { ChooseLevel(level); }
        internal void NextForProbe() { Go(+1); }
        internal void PreviousForProbe() { Go(-1); }
        internal void CaptureForProbe(string path)
        {
            var size = new PixelSize(Math.Max(1, (int)Bounds.Width), Math.Max(1, (int)Bounds.Height));
            using (var bitmap = new RenderTargetBitmap(size, new Vector(96, 96)))
            {
                bitmap.Render(this);
                bitmap.Save(path);
            }
        }
    }

    /// <summary>Les images d'une étape, prêtes à montrer : une capture, plusieurs captures qui
    /// s'enchaînent, ou les vues d'un .gif (lu par Skia, vue par vue).</summary>
    public sealed class HelpMedia : IDisposable
    {
        public const int StillDuration = 2400; // une capture d'une suite reste à l'écran 2,4 s
        public readonly List<Bitmap> Frames = new List<Bitmap>();
        public readonly List<int> Durations = new List<int>();

        public static HelpMedia Load(IList<string> paths)
        {
            var media = new HelpMedia();
            foreach (var path in paths)
            {
                try
                {
                    if (path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) media.AddGif(path);
                    else { media.Frames.Add(new Bitmap(path)); media.Durations.Add(StillDuration); }
                }
                catch (Exception) { } // une image illisible ne casse pas l'aide : l'étape se lit sans elle
            }
            if (media.Frames.Count == 0) { media.Dispose(); return null; }
            return media;
        }

        private void AddGif(string path)
        {
            using (var codec = SKCodec.Create(path))
            {
                if (codec == null) return;
                var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                var count = Math.Max(1, codec.FrameCount);
                using (var canvas = new SKBitmap(info))
                {
                    for (var i = 0; i < count && i < 240; i++)
                    {
                        // Chaque vue se pose sur la précédente (le .gif ne redit que ce qui change).
                        var options = new SKCodecOptions(i, i > 0 ? i - 1 : -1);
                        var result = codec.GetPixels(info, canvas.GetPixels(), options);
                        if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput) break;
                        using (var image = SKImage.FromBitmap(canvas))
                        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                        using (var stream = new MemoryStream(data.ToArray()))
                            Frames.Add(new Bitmap(stream));
                        var duration = codec.FrameInfo != null && i < codec.FrameInfo.Length ? codec.FrameInfo[i].Duration : 0;
                        Durations.Add(duration < 20 ? 100 : duration);
                    }
                }
            }
        }

        public void Dispose()
        {
            foreach (var frame in Frames) frame.Dispose();
            Frames.Clear();
            Durations.Clear();
        }
    }
}
