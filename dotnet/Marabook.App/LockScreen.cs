using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Marabook.App
{
    /// <summary>L'ÉCRAN VERROUILLÉ (26/12/2026) : le cadenas, un titre, une phrase,
    /// un compte facultatif et un bouton — à la place d'une page qui attend quelque
    /// chose de l'auteur·ice. Commun au Profiler (« Tableau verrouillé ») et à
    /// l'Univers (« Univers verrouillé », UniverseLock).</summary>
    internal sealed class LockScreen : Grid
    {
        private readonly TextBlock _title, _phrase, _count;
        private readonly Button _button;

        public event Action ButtonClicked;

        public LockScreen(string tag, string buttonTag, string button, string tip)
        {
            Background = Brushes.Transparent;
            Focusable = true;
            var column = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 6, Tag = tag, MaxWidth = 460 };
            var padlock = Icons.Make("padlock", 54, Chrome.SoftText) as Control;
            if (padlock != null) { padlock.HorizontalAlignment = HorizontalAlignment.Center; padlock.Margin = new Thickness(0, 0, 0, 10); column.Children.Add(padlock); }
            _title = new TextBlock { Foreground = Chrome.Ink, FontSize = 18, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
            _phrase = new TextBlock { Foreground = Chrome.SoftText, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
            _count = new TextBlock { Foreground = Chrome.Ink, FontSize = 15, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0), IsVisible = false, Tag = tag + "-count" };
            _button = Buttons.Text(button, tip, Buttons.Compact, Buttons.Look.Outline);
            _button.HorizontalAlignment = HorizontalAlignment.Center;
            _button.Margin = new Thickness(0, 10, 0, 0);
            _button.Tag = buttonTag;
            _button.Click += delegate { var handler = ButtonClicked; if (handler != null) handler(); };
            column.Children.Add(_title);
            column.Children.Add(_phrase);
            column.Children.Add(_count);
            column.Children.Add(_button);
            Children.Add(column);
        }

        /// <summary>Les textes de l'écran ; un compte nul ne se montre pas.</summary>
        public void Set(string title, string phrase, string count)
        {
            _title.Text = title;
            _phrase.Text = phrase;
            _count.Text = count ?? "";
            _count.IsVisible = !string.IsNullOrEmpty(count);
        }

        internal string TitleForProbe { get { return _title.Text; } }
        internal string PhraseForProbe { get { return _phrase.Text; } }
        internal string CountForProbe { get { return _count.IsVisible ? _count.Text : null; } }
        internal Button ButtonForProbe { get { return _button; } }
    }
}
