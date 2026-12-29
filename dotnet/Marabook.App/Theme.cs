using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace Marabook.App
{
    /// <summary>Le thème (porté de View/Theme.cs, P1) : les gabarits des
    /// boutons et bascules — contour, calme, principal, l'état actif —, les
    /// champs, cases, onglets en chip, listes, arbres, infobulles. Écrit en
    /// code : d'abord les RESSOURCES du thème Simple d'Avalonia remplacées
    /// par les pinceaux mutables de Chrome (menus, combos, barres de
    /// défilement, sélections suivent ainsi la palette et le basculement
    /// clair/sombre), puis des styles et quelques gabarits maison par-dessus.
    /// Rayon 6 px partout ; disabled = opacité 0,45.</summary>
    public static class Theme
    {
        public const double Radius = 6;
        /// <summary>L'espace intérieur d'un champ de texte (5 × 2) — le thème le pose, Ui.WithClear le reprend (31/10).</summary>
        public static readonly Thickness FieldPadding = new Thickness(5, 2);

        /// <summary>L'épaisseur des barres de défilement (le pouce y laisse
        /// 2 px de marge de chaque côté).</summary>
        public const double ScrollBarSize = 12;

        /// <summary>La classe des BASCULES habillées par le thème : Buttons.cs
        /// la pose, et toute ToggleButton fabriquée à la main doit la porter
        /// (Classes = { Theme.Owned }). Les styles de bascules ne touchent
        /// qu'elles — pas les bascules internes des gabarits du thème de base
        /// (l'expanseur d'un TreeViewItem, la flèche d'un ComboBox…). Les
        /// Button, eux, sont TOUS habillés (style implicite, comme en WPF) :
        /// le thème de base n'en glisse aucun dans nos gabarits (28/09).</summary>
        public const string Owned = "mb";

        /// <summary>Les classes des trois apparences (Buttons.Look).</summary>
        public const string Calm = "calm";
        public const string Primary = "primary";

        /// <summary>La pilule des infobulles : gris foncé inversé, la même
        /// dans les deux thèmes.</summary>
        private static readonly SolidColorBrush TipBg = new SolidColorBrush(Color.FromArgb(0xE8, 0x61, 0x61, 0x61));

        /// <summary>Les ressources du thème Simple, remplacées par nos
        /// pinceaux : une seule déclaration de chaque couleur (Chrome), et
        /// les contrôles que nous ne re-gabarisons pas suivent quand même.</summary>
        public static void OverrideResources(IResourceDictionary resources)
        {
            resources["ThemeBackgroundBrush"] = Chrome.RaisedBg;
            resources["ThemeBorderLowBrush"] = Chrome.Border;
            resources["ThemeBorderMidBrush"] = Chrome.BorderStrong;
            resources["ThemeBorderHighBrush"] = Chrome.SoftText;
            resources["ThemeControlLowBrush"] = Chrome.BarBg;
            resources["ThemeControlMidBrush"] = Chrome.BarBgLight;
            resources["ThemeControlMidHighBrush"] = Chrome.Border;
            resources["ThemeControlHighBrush"] = Chrome.BorderStrong;
            resources["ThemeControlVeryHighBrush"] = Chrome.SoftText;
            resources["ThemeControlHighlightLowBrush"] = Chrome.AccentTint;
            resources["ThemeControlHighlightMidBrush"] = Chrome.AccentTint;
            resources["ThemeControlHighlightHighBrush"] = Chrome.AccentSoft;
            resources["ThemeForegroundBrush"] = Chrome.Ink;
            resources["ThemeForegroundLowBrush"] = Chrome.SoftText;
            resources["HighlightBrush"] = Chrome.AccentTint;
            resources["HighlightBrush2"] = Chrome.AccentSoft;
            resources["HighlightForegroundBrush"] = Chrome.AccentStrong;
            resources["ThemeAccentBrush"] = Chrome.Accent;
            resources["ThemeAccentBrush2"] = Chrome.AccentStrong;
            resources["ThemeAccentBrush3"] = Chrome.AccentSoft;
            resources["ThemeAccentBrush4"] = Chrome.AccentTint;
            resources["ErrorBrush"] = Chrome.Danger;
            resources["ErrorLowBrush"] = Chrome.Danger;
            resources["ThemeControlTransparentBrush"] = Brushes.Transparent;
            resources["ThemeBorderThickness"] = new Thickness(1);
            resources["ThemeDisabledOpacity"] = 0.45;
            resources["FontSizeSmall"] = 11.0;
            resources["FontSizeNormal"] = 13.0;
            resources["FontSizeLarge"] = 16.0;
            resources["ScrollBarThickness"] = ScrollBarSize;
            resources["ScrollBarThumbThickness"] = ScrollBarSize - 4;
        }

        public static Styles Build()
        {
            var styles = new Styles();

            // ---- fenêtres et texte
            styles.Add(Style(x => x.OfType<Window>(),
                new Setter(Window.BackgroundProperty, Chrome.RaisedBg),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(TemplatedControl.FontSizeProperty, 13.0)));
            // Pas de style implicite sur TextBlock : l'encre vient de la
            // fenêtre par héritage, et un texte posé dans un bouton principal,
            // une bascule active ou un onglet choisi prend LEUR couleur (le
            // style forçait l'encre sombre sur l'accent, 28/09).
            styles.Add(Style(x => x.OfType<Menu>(),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.BarBg),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(3, 2))));
            styles.Add(Style(x => x.OfType<MenuItem>(),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(4))));
            // Les filets des menus (1/11, Rémi : « pas visibles ») : un trait
            // d'un pixel en encre douce, de l'air au-dessus et au-dessous.
            styles.Add(Style(x => x.OfType<Separator>(),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.SoftText),
                new Setter(Visual.OpacityProperty, 0.45),
                new Setter(Layoutable.HeightProperty, 1.0),
                new Setter(Layoutable.MarginProperty, new Thickness(8, 5, 8, 5))));
            // Les menus contextuels aux coins ronds (29/09) : le cadre du
            // gabarit Simple a des angles droits — coins 8, un peu d'air, un
            // filet. Les sous-menus (Popup d'un MenuItem) prennent les mêmes.
            styles.Add(Style(x => x.OfType<ContextMenu>(),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(8)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(4)),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.Border),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1))));
            styles.Add(Style(x => x.OfType<ContextMenu>().Template().OfType<Border>(),
                new Setter(Border.CornerRadiusProperty, Skin.Corner(8))));
            styles.Add(Style(x => x.OfType<MenuItem>().Template().OfType<Popup>().Child().OfType<Border>(),
                new Setter(Border.CornerRadiusProperty, Skin.Corner(8)),
                new Setter(Border.PaddingProperty, new Thickness(4))));
            // Le menu des zones de texte (10/10) : le flyout d'Avalonia (anglais,
            // angles droits) est remplacé par le nôtre, aux mêmes coins ronds.
            styles.Add(Style(x => x.OfType<MenuFlyoutPresenter>(),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(8)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(4)),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.Border),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1))));
            styles.Add(Style(x => x.OfType<MenuFlyoutPresenter>().Template().OfType<Border>(),
                new Setter(Border.CornerRadiusProperty, Skin.Corner(8))));

            // Les séparateurs : la couleur du fond de fenêtre (invisibles au
            // repos), l'accent doux sous le pointeur.
            styles.Add(Style(x => x.OfType<GridSplitter>(),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.WindowBg)));
            styles.Add(Style(x => x.OfType<GridSplitter>().Class(":pointerover"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.AccentSoft)));

            // ---- boutons : le contour est l'implicite (raised + line-strong),
            // pour TOUT Button — ceux des dialogues et du ruban écrits à la
            // main comme ceux de Buttons.cs (le passage à Avalonia les avait
            // laissés aux angles droits du thème Simple, 28/09).
            var buttonTemplate = new FuncControlTemplate<Button>(Face);
            var toggleTemplate = new FuncControlTemplate<ToggleButton>(Face);
            styles.Add(Style(x => x.OfType<Button>(),
                new Setter(TemplatedControl.TemplateProperty, buttonTemplate),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.RaisedBg),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.BorderStrong),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(7, 3)),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(Radius)),
                new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Hand)),
                new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center),
                new Setter(ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center)));
            styles.Add(Style(x => x.OfType<Button>().Class(":pointerover"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.AccentTint),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.SoftText)));
            styles.Add(Style(x => x.OfType<Button>().Class(":pressed"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.AccentSoft)));
            styles.Add(Style(x => x.OfType<Button>().Class(":disabled"),
                new Setter(Visual.OpacityProperty, 0.45)));

            // calme : transparent au repos, accent-tint au survol, accent-soft enfoncé
            styles.Add(Style(x => x.OfType<Button>().Class(Calm),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent)));
            styles.Add(Style(x => x.OfType<Button>().Class(Calm).Class(":pointerover"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.AccentTint),
                new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent)));
            styles.Add(Style(x => x.OfType<Button>().Class(Calm).Class(":pressed"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.AccentSoft)));

            // principal : accent plein, texte papier, accent-strong enfoncé
            styles.Add(Style(x => x.OfType<Button>().Class(Primary),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.Accent),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.Accent),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.RaisedBg),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.SemiBold)));
            styles.Add(Style(x => x.OfType<Button>().Class(Primary).Class(":pointerover"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.Accent),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.AccentStrong)));
            styles.Add(Style(x => x.OfType<Button>().Class(Primary).Class(":pressed"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.AccentStrong)));

            // ---- bascules : mêmes apparences ; cochée = l'état ACTIF
            styles.Add(Style(x => x.OfType<ToggleButton>().Class(Owned),
                new Setter(TemplatedControl.TemplateProperty, toggleTemplate),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.RaisedBg),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.BorderStrong),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(7, 3)),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(Radius)),
                new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Hand)),
                new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center),
                new Setter(ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center)));
            styles.Add(Style(x => x.OfType<ToggleButton>().Class(Owned).Class(":pointerover"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.AccentTint)));
            styles.Add(Style(x => x.OfType<ToggleButton>().Class(Owned).Class(Calm),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent)));
            styles.Add(Style(x => x.OfType<ToggleButton>().Class(Owned).Class(Calm).Class(":pointerover"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.AccentTint)));
            styles.Add(Style(x => x.OfType<ToggleButton>().Class(Owned).Class(":checked"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.AccentTint),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.AccentSoft),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.AccentStrong)));
            styles.Add(Style(x => x.OfType<ToggleButton>().Class(Owned).Class(":disabled"),
                new Setter(Visual.OpacityProperty, 0.45)));

            // ---- champs : fond de champ (Chrome.FieldBg — pas le papier,
            // qui peut rester blanc au sombre, 30/09), filet, coins 6, accent au clavier
            styles.Add(Style(x => x.OfType<TextBox>(),
                new Setter(TextBox.ContextFlyoutProperty, Ui.BuildTextBoxFlyout()), // Couper / Copier / Coller / Tout sélectionner, en français (10/10)
                new Setter(TemplatedControl.BackgroundProperty, Chrome.FieldBg),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.Border),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(Radius)),
                new Setter(TemplatedControl.PaddingProperty, FieldPadding),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(TextBox.CaretBrushProperty, Chrome.Ink),
                new Setter(TextBox.SelectionBrushProperty, Chrome.Accent),
                new Setter(TextBox.SelectionForegroundBrushProperty, Chrome.PaperBg),
                new Setter(TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center),
                // Le curseur texte sur TOUT le champ (29/09) : le thème ne le
                // pose que sur le présentateur, soit les lignes écrites — dans
                // une zone multiligne, le pointeur restait une flèche sous la
                // ligne active. Cursor s'hérite : les enfants le reçoivent.
                new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Ibeam))));
            // … sauf la barre de défilement d'un champ multiligne, qui reste
            // une flèche comme partout ailleurs.
            styles.Add(Style(x => x.OfType<TextBox>().Descendant().OfType<ScrollBar>(),
                new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Arrow))));
            // Le cadre du gabarit Simple s'appelle « border » (TextBox et
            // ComboBox) ; les coins y sont posés directement (27/09) : le
            // thème de contrôle gardait ses angles droits.
            styles.Add(Style(x => x.OfType<TextBox>().Template().OfType<Border>().Name("border"),
                new Setter(Border.CornerRadiusProperty, Skin.Corner(Radius))));
            styles.Add(Style(x => x.OfType<TextBox>().Class(":pointerover").Template().OfType<Border>().Name("border"),
                new Setter(Border.BorderBrushProperty, Chrome.SoftText),
                new Setter(Border.BackgroundProperty, Chrome.FieldBg)));
            styles.Add(Style(x => x.OfType<TextBox>().Class(":focus").Template().OfType<Border>().Name("border"),
                new Setter(Border.BorderBrushProperty, Chrome.Accent),
                new Setter(Border.BackgroundProperty, Chrome.FieldBg)));
            // Un champ PAPIER (classe « paper », hotfix 1.0.3-a) : le Texte libre
            // d'une fiche est une feuille, pas un champ — sa face reste celle du
            // papier au survol et au clavier. Avant, le gabarit repassait au
            // fond de champ (sombre) dès le focus, avec l'encre du papier
            // (sombre sous « papier blanc en sombre ») : texte noir sur fond
            // sombre, et un éclair blanc du papier à chaque perte de focus.
            // …et son caret est de l'encre du papier (sombre sur papier blanc en
            // sombre), pas de l'encre de l'interface — il était blanc sur blanc.
            styles.Add(Style(x => x.OfType<TextBox>().Class("paper"),
                new Setter(TextBox.CaretBrushProperty, Chrome.PaperInk),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.PaperInk)));
            styles.Add(Style(x => x.OfType<TextBox>().Class("paper").Class(":pointerover").Template().OfType<Border>().Name("border"),
                new Setter(Border.BorderBrushProperty, Brushes.Transparent),
                new Setter(Border.BackgroundProperty, Chrome.PaperBg)));
            styles.Add(Style(x => x.OfType<TextBox>().Class("paper").Class(":focus").Template().OfType<Border>().Name("border"),
                new Setter(Border.BorderBrushProperty, Brushes.Transparent),
                new Setter(Border.BackgroundProperty, Chrome.PaperBg)));
            // Une ZONE de gabarit (classe « zone », 2.1.0, 28/12, Rémi : « le
            // hover des zones les fonce, rendant un texte noir illisible ») :
            // un champ posé SUR la page — sa face reste le papier au survol
            // comme au clavier, seul son liseré change.
            styles.Add(Style(x => x.OfType<TextBox>().Class("zone"),
                new Setter(TextBox.CaretBrushProperty, Chrome.PaperInk),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.PaperInk)));
            styles.Add(Style(x => x.OfType<TextBox>().Class("zone").Template().OfType<Border>().Name("border"),
                new Setter(Border.BackgroundProperty, Brushes.Transparent)));
            styles.Add(Style(x => x.OfType<TextBox>().Class("zone").Class(":pointerover").Template().OfType<Border>().Name("border"),
                new Setter(Border.BorderBrushProperty, Chrome.PaperSoftInk),
                new Setter(Border.BackgroundProperty, Chrome.PaperBg)));
            styles.Add(Style(x => x.OfType<TextBox>().Class("zone").Class(":focus").Template().OfType<Border>().Name("border"),
                new Setter(Border.BorderBrushProperty, Chrome.Accent),
                new Setter(Border.BackgroundProperty, Chrome.PaperBg)));
            styles.Add(Style(x => x.OfType<TextBox>().Class(":disabled"),
                new Setter(Visual.OpacityProperty, 0.45)));

            // ---- combos : le même champ, coins 6, flèche discrète
            styles.Add(Style(x => x.OfType<ComboBox>(),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.FieldBg),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.Border),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(Radius)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(6, 2, 2, 2)),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink)));
            styles.Add(Style(x => x.OfType<ComboBox>().Template().OfType<Border>().Name("border"),
                new Setter(Border.CornerRadiusProperty, Skin.Corner(Radius))));
            styles.Add(Style(x => x.OfType<ComboBox>().Class(":pointerover").Template().OfType<Border>().Name("border"),
                new Setter(Border.BorderBrushProperty, Chrome.SoftText),
                new Setter(Border.BackgroundProperty, Chrome.FieldBg)));
            styles.Add(Style(x => x.OfType<ComboBox>().Class(":focus").Template().OfType<Border>().Name("border"),
                new Setter(Border.BorderBrushProperty, Chrome.Accent),
                new Setter(Border.BackgroundProperty, Chrome.FieldBg)));
            styles.Add(Style(x => x.OfType<ComboBox>().Class(":disabled"),
                new Setter(Visual.OpacityProperty, 0.45)));
            // La liste déroulante (30/09) : le cadre du gabarit Simple (Popup
            // > Border sans nom) a des angles droits et colle aux lignes —
            // coins 8, un filet, 4 px d'air, le fond des champs, comme les
            // menus contextuels. Les lignes : plus hautes et plus larges
            // (8×4), coins 4, l'encre ; la ligne choisie en accent fort sur
            // accent-tint (le thème de base pose déjà les fonds de survol et
            // de sélection sur nos pinceaux d'accent).
            styles.Add(Style(x => x.OfType<ComboBox>().Template().OfType<Popup>().Child().OfType<Border>(),
                new Setter(Border.CornerRadiusProperty, Skin.Corner(8)),
                new Setter(Border.PaddingProperty, new Thickness(4)),
                new Setter(Border.BackgroundProperty, Chrome.FieldBg),
                new Setter(Border.BorderBrushProperty, Chrome.Border),
                new Setter(Border.BorderThicknessProperty, new Thickness(1))));
            // LA LARGEUR DE LA LISTE (31/10, Rémi) : la liste déroulante garde
            // la largeur du champ qui l'ouvre — un choix au texte trop long
            // ne l'élargit plus (il se coupe d'une ellipse), dans toute l'app.
            styles.Add(Style(x => x.OfType<ComboBox>().Template().OfType<Popup>().Child().OfType<Border>(),
                new Setter(Layoutable.MaxWidthProperty, new Binding("Bounds.Width") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) })));
            // …sauf les listes qui ont BESOIN de déborder (31/10, Rémi : polices
            // et tailles « illisibles ») : la classe « wide-list » rend la largeur libre.
            styles.Add(Style(x => x.OfType<ComboBox>().Class("wide-list").Template().OfType<Popup>().Child().OfType<Border>(),
                new Setter(Layoutable.MaxWidthProperty, double.PositiveInfinity)));
            styles.Add(Style(x => x.OfType<ComboBoxItem>().Descendant().OfType<TextBlock>(),
                new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis)));
            styles.Add(Style(x => x.OfType<ComboBox>().Descendant().OfType<TextBlock>(),
                new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis)));
            styles.Add(Style(x => x.OfType<ComboBoxItem>(),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(8, 4)),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(4))));
            styles.Add(Style(x => x.OfType<ComboBoxItem>().Class(":selected"),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.AccentStrong)));

            // ---- barres de défilement : une piste transparente, un pouce
            // arrondi de 8 px dans une bande de 12, sans flèches (le style
            // WPF) — le gabarit Simple (flèches, pouce carré, piste grise)
            // était hors cadre (27/09).
            var vScroll = new FuncControlTemplate<ScrollBar>(delegate(ScrollBar parent, INameScope scope) { return ScrollBarFace(scope, true); });
            var hScroll = new FuncControlTemplate<ScrollBar>(delegate(ScrollBar parent, INameScope scope) { return ScrollBarFace(scope, false); });
            styles.Add(Style(x => x.OfType<ScrollBar>(),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent)));
            styles.Add(Style(x => x.OfType<ScrollBar>().Class(":vertical"),
                new Setter(TemplatedControl.TemplateProperty, vScroll),
                new Setter(Layoutable.WidthProperty, ScrollBarSize)));
            styles.Add(Style(x => x.OfType<ScrollBar>().Class(":horizontal"),
                new Setter(TemplatedControl.TemplateProperty, hScroll),
                new Setter(Layoutable.HeightProperty, ScrollBarSize)));
            styles.Add(Style(x => x.OfType<ScrollBar>().Template().OfType<Thumb>(),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.BorderStrong)));
            styles.Add(Style(x => x.OfType<ScrollBar>().Template().OfType<Thumb>().Class(":pointerover"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.SoftText)));
            styles.Add(Style(x => x.OfType<ScrollBar>().Template().OfType<Thumb>().Class(":pressed"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.SoftText)));
            styles.Add(Style(x => x.OfType<ScrollBar>().Class(":vertical").Template().OfType<Thumb>(),
                new Setter(Layoutable.WidthProperty, ScrollBarSize),
                new Setter(Layoutable.MinHeightProperty, 28.0)));
            styles.Add(Style(x => x.OfType<ScrollBar>().Class(":horizontal").Template().OfType<Thumb>(),
                new Setter(Layoutable.HeightProperty, ScrollBarSize),
                new Setter(Layoutable.MinWidthProperty, 28.0)));

            // ---- cases à cocher : un carré 16, coins 4, accent plein cochée
            styles.Add(Style(x => x.OfType<CheckBox>(),
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<CheckBox>(CheckFace)),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Hand))));
            styles.Add(Style(x => x.OfType<CheckBox>().Template().OfType<Border>().Name("Box"),
                new Setter(Border.BackgroundProperty, Chrome.FieldBg),
                new Setter(Border.BorderBrushProperty, Chrome.Border)));
            styles.Add(Style(x => x.OfType<CheckBox>().Template().OfType<Path>().Name("Check"),
                new Setter(Visual.IsVisibleProperty, false)));
            styles.Add(Style(x => x.OfType<CheckBox>().Class(":pointerover").Template().OfType<Border>().Name("Box"),
                new Setter(Border.BorderBrushProperty, Chrome.Accent)));
            styles.Add(Style(x => x.OfType<CheckBox>().Class(":checked").Template().OfType<Border>().Name("Box"),
                new Setter(Border.BackgroundProperty, Chrome.Accent),
                new Setter(Border.BorderBrushProperty, Chrome.Accent)));
            styles.Add(Style(x => x.OfType<CheckBox>().Class(":checked").Template().OfType<Path>().Name("Check"),
                new Setter(Visual.IsVisibleProperty, true)));
            // L'état « mixte » d'une case à trois états (02/12 : « Chapitrage & Pagination » sur plusieurs
            // écrits) : un tiret d'accent dans le carré — sans lui, « mixte » se lisait « décoché ».
            styles.Add(Style(x => x.OfType<CheckBox>().Template().OfType<Border>().Name("Dash"),
                new Setter(Visual.IsVisibleProperty, false),
                new Setter(Border.BackgroundProperty, Chrome.Accent)));
            styles.Add(Style(x => x.OfType<CheckBox>().Class(":indeterminate").Template().OfType<Border>().Name("Dash"),
                new Setter(Visual.IsVisibleProperty, true)));
            styles.Add(Style(x => x.OfType<CheckBox>().Class(":indeterminate").Template().OfType<Border>().Name("Box"),
                new Setter(Border.BorderBrushProperty, Chrome.Accent)));
            styles.Add(Style(x => x.OfType<CheckBox>().Class(":disabled"),
                new Setter(Visual.OpacityProperty, 0.45)));

            // ---- LES BASCULES DES PRÉFÉRENCES (25/11, Rémi : « remplace TOUTES les checkbox par des
            // on/off buttons animés ») : dans la fenêtre des Préférences, toute case à cocher — les
            // siennes et celles des panneaux qu'elle héberge — prend le visage d'un interrupteur :
            // une piste, un bouton qui glisse (SwitchFace). La case reste une CheckBox : rien ne
            // change pour le code qui la lit, ni pour le clavier (Espace). Ces règles viennent APRÈS
            // celles de la case : à priorité égale, la dernière l'emporte. (La fenêtre est reconnue à sa
            // CLASSE « switches » : une fenêtre dérivée garde la clé de style de Window, un sélecteur
            // par type ne la verrait pas.)
            styles.Add(Style(x => x.OfType<Window>().Class(Switches).Descendant().OfType<CheckBox>(),
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<CheckBox>(SwitchFace))));
            styles.Add(Style(x => x.OfType<Window>().Class(Switches).Descendant().OfType<CheckBox>().Template().OfType<Border>().Name("Track"),
                new Setter(Border.BackgroundProperty, Chrome.FieldBg),
                new Setter(Border.BorderBrushProperty, Chrome.BorderStrong)));
            styles.Add(Style(x => x.OfType<Window>().Class(Switches).Descendant().OfType<CheckBox>().Template().OfType<Border>().Name("Knob"),
                new Setter(Border.BackgroundProperty, Chrome.SoftText),
                new Setter(Visual.RenderTransformProperty, SwitchOff)));
            styles.Add(Style(x => x.OfType<Window>().Class(Switches).Descendant().OfType<CheckBox>().Class(":pointerover").Template().OfType<Border>().Name("Track"),
                new Setter(Border.BorderBrushProperty, Chrome.Accent)));
            styles.Add(Style(x => x.OfType<Window>().Class(Switches).Descendant().OfType<CheckBox>().Class(":checked").Template().OfType<Border>().Name("Track"),
                new Setter(Border.BackgroundProperty, Chrome.Accent),
                new Setter(Border.BorderBrushProperty, Chrome.Accent)));
            styles.Add(Style(x => x.OfType<Window>().Class(Switches).Descendant().OfType<CheckBox>().Class(":checked").Template().OfType<Border>().Name("Knob"),
                new Setter(Border.BackgroundProperty, Brushes.White),
                new Setter(Visual.RenderTransformProperty, SwitchOn)));

            // ---- boutons radio : un rond 16, point blanc sur accent plein choisi
            styles.Add(Style(x => x.OfType<RadioButton>(),
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<RadioButton>(RadioFace)),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Hand))));
            styles.Add(Style(x => x.OfType<RadioButton>().Template().OfType<Border>().Name("Box"),
                new Setter(Border.BackgroundProperty, Chrome.FieldBg),
                new Setter(Border.BorderBrushProperty, Chrome.Border)));
            styles.Add(Style(x => x.OfType<RadioButton>().Template().OfType<Ellipse>().Name("Dot"),
                new Setter(Visual.IsVisibleProperty, false)));
            styles.Add(Style(x => x.OfType<RadioButton>().Class(":pointerover").Template().OfType<Border>().Name("Box"),
                new Setter(Border.BorderBrushProperty, Chrome.Accent)));
            styles.Add(Style(x => x.OfType<RadioButton>().Class(":checked").Template().OfType<Border>().Name("Box"),
                new Setter(Border.BackgroundProperty, Chrome.Accent),
                new Setter(Border.BorderBrushProperty, Chrome.Accent)));
            styles.Add(Style(x => x.OfType<RadioButton>().Class(":checked").Template().OfType<Ellipse>().Name("Dot"),
                new Setter(Visual.IsVisibleProperty, true)));
            styles.Add(Style(x => x.OfType<RadioButton>().Class(":disabled"),
                new Setter(Visual.OpacityProperty, 0.45)));

            // ---- onglets en CHIP : l'actif est une pastille d'accent, texte papier
            styles.Add(Style(x => x.OfType<TabControl>(),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(4))));
            // Le ruban (classe « ribbon ») rend son Tag — l'axe d'affichage
            // Pages / Brouillon / Calme — à droite de la rangée des chips,
            // comme le gabarit RibbonTabs de WPF. Le thème de contrôle
            // d'Avalonia ignorait le Tag : les modes avaient disparu (29/09).
            styles.Add(Style(x => x.OfType<TabControl>().Class("ribbon"),
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<TabControl>(RibbonTabsFace))));
            // Les onglets en COLONNE (classe « column », Préférences 24/10) :
            // une pile de chips alignées à gauche, pleine largeur de colonne,
            // la colonne elle-même sur le fond du chrome avec un filet à droite.
            styles.Add(Style(x => x.OfType<TabControl>().Class("column").Descendant().OfType<TabItem>(),
                new Setter(Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch),
                new Setter(Layoutable.MinWidthProperty, 170.0),
                new Setter(Layoutable.MarginProperty, new Thickness(8, 2, 8, 2)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(12, 6)),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(8))));
            styles.Add(Style(x => x.OfType<TabControl>().Class("column").Template().OfType<ItemsPresenter>().Name("PART_ItemsPresenter"),
                new Setter(Layoutable.MarginProperty, new Thickness(0, 4, 8, 0))));
            // Encre et graisse sont posées sur l'EN-TÊTE (Bg), jamais sur le
            // TabItem : son contenu en hériterait (règle héritée de WPF, b42).
            styles.Add(Style(x => x.OfType<TabItem>(),
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<TabItem>(ChipFace)),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(12)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(12, 4)),
                new Setter(Layoutable.MarginProperty, new Thickness(3, 4, 0, 4)),
                new Setter(TemplatedControl.FontSizeProperty, 13.0),
                new Setter(Layoutable.MinHeightProperty, 0.0)));
            styles.Add(Style(x => x.OfType<TabItem>().Template().OfType<Border>().Name("Bg"),
                new Setter(TextElement.ForegroundProperty, Chrome.SoftText),
                new Setter(TextElement.FontWeightProperty, FontWeight.SemiBold), // un cran de plus (28/09)
                new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Hand))));
            styles.Add(Style(x => x.OfType<TabItem>().Class(":pointerover"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.AccentTint)));
            styles.Add(Style(x => x.OfType<TabItem>().Class(":selected"),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.Accent),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.Accent)));
            styles.Add(Style(x => x.OfType<TabItem>().Class(":selected").Template().OfType<Border>().Name("Bg"),
                new Setter(TextElement.ForegroundProperty, Chrome.RaisedBg),
                new Setter(TextElement.FontWeightProperty, FontWeight.Bold)));
            // Un onglet désactivé (Gabarit pour un écrit de livre, 29/10) : son
            // libellé en gris clair, sans main — on voit qu'il est inerte.
            styles.Add(Style(x => x.OfType<TabItem>().Class(":disabled").Template().OfType<Border>().Name("Bg"),
                new Setter(TextElement.ForegroundProperty, Chrome.FaintText),
                new Setter(TextElement.FontWeightProperty, FontWeight.Normal),
                new Setter(Visual.OpacityProperty, 0.6),
                new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Arrow))));

            // ---- listes et arbres : la ligne active en accent-tint
            styles.Add(Style(x => x.OfType<ListBox>(),
                new Setter(TemplatedControl.BackgroundProperty, Chrome.FieldBg),
                new Setter(TemplatedControl.BorderBrushProperty, Chrome.Border),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(Radius)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(2))));
            styles.Add(Style(x => x.OfType<ListBoxItem>(),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(6, 3)),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(4))));
            // La ligne CHOISIE d'une liste, survolée avec le clavier dedans (21/11,
            // Rémi : « Nouveau projet » en sombre) : le thème de base la passait à
            // l'accent FORT — clair au sombre, sous une encre claire : illisible.
            // Elle reste sur l'accent doux, comme la ligne choisie au repos.
            styles.Add(Style(x => x.OfType<ListBoxItem>().Class(":selected").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                new Setter(ContentPresenter.BackgroundProperty, Chrome.AccentTint)));
            styles.Add(Style(x => x.OfType<ListBoxItem>().Class(":selected").Class(":focus").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                new Setter(ContentPresenter.BackgroundProperty, Chrome.AccentSoft)));
            styles.Add(Style(x => x.OfType<ListBoxItem>().Class(":selected").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                new Setter(ContentPresenter.BackgroundProperty, Chrome.AccentSoft)));
            styles.Add(Style(x => x.OfType<ListBoxItem>().Class(":selected").Class(":focus").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                new Setter(ContentPresenter.BackgroundProperty, Chrome.AccentSoft)));
            styles.Add(Style(x => x.OfType<ComboBoxItem>().Class(":selected").Class(":focus").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                new Setter(ContentPresenter.BackgroundProperty, Chrome.AccentSoft)));
            styles.Add(Style(x => x.OfType<ComboBoxItem>().Class(":selected").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"),
                new Setter(ContentPresenter.BackgroundProperty, Chrome.AccentSoft)));
            styles.Add(Style(x => x.OfType<TreeView>(),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0))));
            styles.Add(Style(x => x.OfType<TreeViewItem>(),
                new Setter(TemplatedControl.ForegroundProperty, Chrome.Ink),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(Radius))));
            // La ligne choisie de l'arbre (30/09) : UNE bande d'accent-tint,
            // la même que l'arbre ait le clavier ou non et sous le pointeur
            // (le thème Simple fonçait la bande au focus et au survol : une
            // fiche, qui laisse le clavier à l'arbre, ne se surlignait pas
            // comme un écrit) ; le survol d'une autre ligne, à peine relevé.
            // Le survol se pose sur la BANDE (SelectionBorder:pointerover), pas
            // sur le TreeViewItem : la pseudo-classe de l'item vaut aussi pour
            // ses ancêtres — survoler un écrit relevait le livre et la racine (30/09).
            styles.Add(Style(x => x.OfType<TreeViewItem>().Template().OfType<Border>().Name("SelectionBorder").Class(":pointerover"),
                new Setter(Border.BackgroundProperty, Chrome.BarBgLight)));
            // La ligne ACTIVE en AccentSoft (09/10) : l'AccentTint se confondait
            // avec le survol, l'élément ouvert ne se voyait pas assez (Rémi).
            styles.Add(Style(x => x.OfType<TreeViewItem>().Class(":selected").Template().OfType<Border>().Name("SelectionBorder"),
                new Setter(Border.BackgroundProperty, Chrome.AccentSoft)));
            styles.Add(Style(x => x.OfType<TreeViewItem>().Class(":selected").Class(":focus").Template().OfType<Border>().Name("SelectionBorder"),
                new Setter(Border.BackgroundProperty, Chrome.AccentSoft)));
            styles.Add(Style(x => x.OfType<TreeViewItem>().Class(":selected").Template().OfType<Border>().Name("SelectionBorder").Class(":pointerover"),
                new Setter(Border.BackgroundProperty, Chrome.AccentSoft)));
            styles.Add(Style(x => x.OfType<TreeViewItem>().Class(":selected").Class(":focus").Template().OfType<Border>().Name("SelectionBorder").Class(":pointerover"),
                new Setter(Border.BackgroundProperty, Chrome.AccentSoft)));

            // ---- infobulles : pilule inversée, texte blanc compact, et la
            // FLÈCHE qui pointe le contrôle (28/09 : perdue au portage). La
            // bulle se pose SOUS le contrôle (et non au pointeur) pour que la
            // flèche vise quelque chose : le placement est posé par style sur
            // tous les contrôles (Is<Control> : les dérivés aussi), l'écart
            // vertical avec. PIÈGE : OverrideDefaultValue<Control> lève
            // « Metadata is already set » — la propriété attachée est
            // déclarée pour Control, ses métadonnées existent déjà.
            styles.Add(Style(x => x.Is<Control>(),
                new Setter(ToolTip.PlacementProperty, PlacementMode.Bottom),
                new Setter(ToolTip.VerticalOffsetProperty, 2.0)));
            styles.Add(Style(x => x.OfType<ToolTip>(),
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<ToolTip>(TipFace)),
                new Setter(TemplatedControl.BackgroundProperty, TipBg),
                new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.CornerRadiusProperty, Skin.Corner(4)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(8, 4, 8, 5)),
                new Setter(TemplatedControl.ForegroundProperty, Brushes.White),
                new Setter(TemplatedControl.FontSizeProperty, 11.0)));

            // ---- curseurs
            styles.Add(Style(x => x.OfType<Slider>(),
                new Setter(InputElement.CursorProperty, new Cursor(StandardCursorType.Hand))));

            // ---- le skin (21/11) : ses styles par-dessus ; rien pour « modern ».
            Skin.AddStyles(styles);
            // ---- l'accessibilité (22/11) : en tout dernier ; rien tant que rien n'est coché.
            Accessibility.AddStyles(styles);
            return styles;
        }

        /// <summary>Le visage commun des boutons : un cadre arrondi qui suit
        /// Background / BorderBrush / CornerRadius du contrôle (donc ses
        /// états), le contenu centré dedans.</summary>
        private static Control Face(TemplatedControl parent, INameScope scope)
        {
            var presenter = new ContentPresenter { Name = "Presenter" };
            presenter.Bind(ContentPresenter.ContentProperty, new TemplateBinding(ContentControl.ContentProperty), BindingPriority.Template);
            presenter.Bind(ContentPresenter.ContentTemplateProperty, new TemplateBinding(ContentControl.ContentTemplateProperty), BindingPriority.Template);
            presenter.Bind(ContentPresenter.PaddingProperty, new TemplateBinding(TemplatedControl.PaddingProperty), BindingPriority.Template);
            presenter.Bind(ContentPresenter.HorizontalContentAlignmentProperty, new TemplateBinding(ContentControl.HorizontalContentAlignmentProperty), BindingPriority.Template);
            presenter.Bind(ContentPresenter.VerticalContentAlignmentProperty, new TemplateBinding(ContentControl.VerticalContentAlignmentProperty), BindingPriority.Template);
            var border = new Border { Name = "Bg", Child = presenter };
            border.Bind(Border.BackgroundProperty, new TemplateBinding(TemplatedControl.BackgroundProperty), BindingPriority.Template);
            border.Bind(Border.BorderBrushProperty, new TemplateBinding(TemplatedControl.BorderBrushProperty), BindingPriority.Template);
            border.Bind(Border.BorderThicknessProperty, new TemplateBinding(TemplatedControl.BorderThicknessProperty), BindingPriority.Template);
            border.Bind(Border.CornerRadiusProperty, new TemplateBinding(TemplatedControl.CornerRadiusProperty), BindingPriority.Template);
            presenter.RegisterInNameScope(scope);
            border.RegisterInNameScope(scope);
            return border;
        }

        /// <summary>L'onglet en chip : la pastille (Bg) suit Background /
        /// BorderBrush / CornerRadius du TabItem, l'en-tête au centre.</summary>
        private static Control ChipFace(TemplatedControl parent, INameScope scope)
        {
            var presenter = new ContentPresenter { Name = "Header", VerticalAlignment = VerticalAlignment.Center };
            presenter.Bind(ContentPresenter.ContentProperty, new TemplateBinding(HeaderedContentControl.HeaderProperty), BindingPriority.Template);
            presenter.Bind(ContentPresenter.ContentTemplateProperty, new TemplateBinding(HeaderedContentControl.HeaderTemplateProperty), BindingPriority.Template);
            // À côté de l'en-tête, le cimier de l'onglet choisi (« Ascension », 25/11 — il ne peint rien ailleurs).
            var layers = new Panel();
            layers.Children.Add(presenter);
            var border = new Border { Name = "Bg", Child = layers };
            var tab = parent as TabItem;
            if (tab != null) layers.Children.Add(new TabCrest(tab, border));
            border.Bind(Border.BackgroundProperty, new TemplateBinding(TemplatedControl.BackgroundProperty), BindingPriority.Template);
            border.Bind(Border.BorderBrushProperty, new TemplateBinding(TemplatedControl.BorderBrushProperty), BindingPriority.Template);
            border.Bind(Border.BorderThicknessProperty, new TemplateBinding(TemplatedControl.BorderThicknessProperty), BindingPriority.Template);
            border.Bind(Border.CornerRadiusProperty, new TemplateBinding(TemplatedControl.CornerRadiusProperty), BindingPriority.Template);
            border.Bind(Border.PaddingProperty, new TemplateBinding(TemplatedControl.PaddingProperty), BindingPriority.Template);
            presenter.RegisterInNameScope(scope);
            border.RegisterInNameScope(scope);
            return border;
        }

        /// <summary>Le ruban : la rangée des chips (PART_ItemsPresenter) avec,
        /// à sa droite, le contenu du Tag (l'axe d'affichage) ; dessous, le
        /// contenu de l'onglet (PART_SelectedContentHost) sur toute la largeur.</summary>
        private static Control RibbonTabsFace(TabControl parent, INameScope scope)
        {
            var extra = new ContentPresenter { Name = "Extra", VerticalAlignment = VerticalAlignment.Top };
            extra.Bind(ContentPresenter.ContentProperty, new TemplateBinding(Control.TagProperty), BindingPriority.Template);
            var chips = new ItemsPresenter { Name = "PART_ItemsPresenter" };
            chips.Bind(ItemsPresenter.ItemsPanelProperty, new TemplateBinding(ItemsControl.ItemsPanelProperty), BindingPriority.Template);
            // Une seule rangée (26/12) : la bande répartit les onglets, leur menu « … » et l'axe d'affichage.
            var strip = new RibbonStrip(parent, chips, extra) { Name = "Strip" };
            DockPanel.SetDock(strip, Dock.Top);
            var content = new ContentPresenter { Name = "PART_SelectedContentHost" };
            content.Bind(ContentPresenter.ContentProperty, new TemplateBinding(TabControl.SelectedContentProperty), BindingPriority.Template);
            content.Bind(ContentPresenter.ContentTemplateProperty, new TemplateBinding(TabControl.SelectedContentTemplateProperty), BindingPriority.Template);
            content.Bind(Layoutable.MarginProperty, new TemplateBinding(TemplatedControl.PaddingProperty), BindingPriority.Template);
            var root = new DockPanel();
            root.Children.Add(strip);
            root.Children.Add(content);
            var border = new Border { Child = root };
            border.Bind(Border.BackgroundProperty, new TemplateBinding(TemplatedControl.BackgroundProperty), BindingPriority.Template);
            border.Bind(Border.BorderBrushProperty, new TemplateBinding(TemplatedControl.BorderBrushProperty), BindingPriority.Template);
            border.Bind(Border.BorderThicknessProperty, new TemplateBinding(TemplatedControl.BorderThicknessProperty), BindingPriority.Template);
            extra.RegisterInNameScope(scope);
            chips.RegisterInNameScope(scope);
            content.RegisterInNameScope(scope);
            strip.RegisterInNameScope(scope);
            return border;
        }

        /// <summary>La case à cocher : le carré (Box), la coche (Check, cachée
        /// tant que la case n'est pas cochée), le libellé.</summary>
        private static Control CheckFace(TemplatedControl parent, INameScope scope)
        {
            // PIÈGE (27/09) : aucune valeur LOCALE sur ce que les styles
            // d'état doivent changer (visibilité de la coche, fond et filet
            // du carré) — une valeur locale prime sur tout style, et la case
            // cochée restait vide. Le repos est posé par les styles aussi.
            var check = new Path
            {
                Name = "Check",
                Data = Geometry.Parse("M3,8 L7,12 13,4"),
                Stroke = Brushes.White,
                StrokeThickness = 2,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(3)
            };
            var box = new Border
            {
                Name = "Box",
                Width = 16,
                Height = 16,
                CornerRadius = Skin.Corner(4),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center
            };
            // Le tiret de l'état « mixte » (02/12), par-dessus la coche : l'un ou l'autre, jamais les deux.
            var dash = new Border { Name = "Dash", Width = 8, Height = 2, CornerRadius = new CornerRadius(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var marks = new Panel();
            marks.Children.Add(check);
            marks.Children.Add(dash);
            box.Child = marks;
            dash.RegisterInNameScope(scope);
            var presenter = new ContentPresenter
            {
                Name = "Label",
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            presenter.Bind(ContentPresenter.ContentProperty, new TemplateBinding(ContentControl.ContentProperty), BindingPriority.Template);
            presenter.Bind(ContentPresenter.ContentTemplateProperty, new TemplateBinding(ContentControl.ContentTemplateProperty), BindingPriority.Template);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
            row.Children.Add(box);
            row.Children.Add(presenter);
            check.RegisterInNameScope(scope);
            box.RegisterInNameScope(scope);
            presenter.RegisterInNameScope(scope);
            return row;
        }

        /// <summary>La classe d'une fenêtre dont les cases à cocher sont des interrupteurs (les Préférences).</summary>
        public const string Switches = "switches";

        /// <summary>La course du bouton d'un interrupteur, éteint et allumé.</summary>
        public const double SwitchWidth = 32, SwitchHeight = 18, SwitchKnob = 12, SwitchTravel = SwitchWidth - SwitchKnob - 6;
        private static readonly Avalonia.Media.Transformation.TransformOperations SwitchOff = Avalonia.Media.Transformation.TransformOperations.Parse("translateX(0px)");
        private static readonly Avalonia.Media.Transformation.TransformOperations SwitchOn = Avalonia.Media.Transformation.TransformOperations.Parse("translateX(" + SwitchTravel.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px)");

        /// <summary>L'INTERRUPTEUR (25/11) : une piste arrondie (Track) et son bouton (Knob), qui glisse
        /// d'un bord à l'autre en 160 ms quand la case change — la piste change de couleur du même
        /// pas. Animations coupées dans les Préférences : il saute, sans transition. Comme pour la
        /// case (CheckFace) : aucune valeur locale sur ce que les styles d'état changent.</summary>
        private static Control SwitchFace(TemplatedControl parent, INameScope scope)
        {
            var knob = new Border
            {
                Name = "Knob",
                Width = SwitchKnob,
                Height = SwitchKnob,
                CornerRadius = new CornerRadius(SwitchKnob / 2),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0)
            };
            var track = new Border
            {
                Name = "Track",
                Width = SwitchWidth,
                Height = SwitchHeight,
                CornerRadius = new CornerRadius(SwitchHeight / 2),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = knob
            };
            Skin.KeepCorners(track); // un interrupteur reste rond sous tous les skins
            Skin.KeepCorners(knob);
            if (Settings.AppSettings.Animations)
            {
                var pace = TimeSpan.FromMilliseconds(160);
                knob.Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = pace, Easing = new Avalonia.Animation.Easings.CubicEaseInOut() },
                    new Avalonia.Animation.BrushTransition { Property = Border.BackgroundProperty, Duration = pace }
                };
                track.Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.BrushTransition { Property = Border.BackgroundProperty, Duration = pace },
                    new Avalonia.Animation.BrushTransition { Property = Border.BorderBrushProperty, Duration = pace }
                };
            }
            var presenter = new ContentPresenter
            {
                Name = "Label",
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            presenter.Bind(ContentPresenter.ContentProperty, new TemplateBinding(ContentControl.ContentProperty), BindingPriority.Template);
            presenter.Bind(ContentPresenter.ContentTemplateProperty, new TemplateBinding(ContentControl.ContentTemplateProperty), BindingPriority.Template);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
            row.Children.Add(track);
            row.Children.Add(presenter);
            knob.RegisterInNameScope(scope);
            track.RegisterInNameScope(scope);
            presenter.RegisterInNameScope(scope);
            return row;
        }

        /// <summary>L'infobulle : une petite flèche vers le haut (vers le
        /// contrôle, la bulle se pose dessous) puis la pilule ; les deux
        /// suivent Background, la pilule aussi CornerRadius et Padding.</summary>
        private static Control TipFace(TemplatedControl parent, INameScope scope)
        {
            var arrow = new Path
            {
                Name = "Arrow",
                Data = Geometry.Parse("M0,6 L6,0 L12,6 Z"),
                Width = 12,
                Height = 6,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(14, 0, 0, 0)
            };
            arrow.Bind(Shape.FillProperty, new TemplateBinding(TemplatedControl.BackgroundProperty), BindingPriority.Template);
            var presenter = new ContentPresenter { Name = "PART_ContentPresenter" };
            presenter.Bind(ContentPresenter.ContentProperty, new TemplateBinding(ContentControl.ContentProperty), BindingPriority.Template);
            presenter.Bind(ContentPresenter.ContentTemplateProperty, new TemplateBinding(ContentControl.ContentTemplateProperty), BindingPriority.Template);
            presenter.Bind(ContentPresenter.PaddingProperty, new TemplateBinding(TemplatedControl.PaddingProperty), BindingPriority.Template);
            var pill = new Border { Name = "Pill", Child = presenter };
            pill.Bind(Border.BackgroundProperty, new TemplateBinding(TemplatedControl.BackgroundProperty), BindingPriority.Template);
            pill.Bind(Border.CornerRadiusProperty, new TemplateBinding(TemplatedControl.CornerRadiusProperty), BindingPriority.Template);
            // La bulle posée À GAUCHE de sa cible (25/11, Rémi : le verrou du rail, le marqueur de
            // veuve) : la flèche du haut s'efface, celle-ci pointe vers la droite, à mi-hauteur.
            var side = new Path
            {
                Name = "ArrowSide",
                Data = Geometry.Parse("M0,0 L6,6 L0,12 Z"),
                Width = 6,
                Height = 12,
                VerticalAlignment = VerticalAlignment.Center,
                IsVisible = false
            };
            side.Bind(Shape.FillProperty, new TemplateBinding(TemplatedControl.BackgroundProperty), BindingPriority.Template);
            // La bulle posée À DROITE de sa cible (02/12, Rémi : les boutons flottants de l'écrit) :
            // la même flèche de côté, en miroir, AVANT la pilule — elle pointe vers la gauche.
            var sideLeft = new Path
            {
                Name = "ArrowSideLeft",
                Data = Geometry.Parse("M6,0 L0,6 L6,12 Z"),
                Width = 6,
                Height = 12,
                VerticalAlignment = VerticalAlignment.Center,
                IsVisible = false
            };
            sideLeft.Bind(Shape.FillProperty, new TemplateBinding(TemplatedControl.BackgroundProperty), BindingPriority.Template);
            var column = new Grid();
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            column.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            column.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            column.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(arrow, 1);
            Grid.SetRow(pill, 1);
            Grid.SetColumn(pill, 1);
            Grid.SetRow(side, 1);
            Grid.SetColumn(side, 2);
            Grid.SetRow(sideLeft, 1);
            column.Children.Add(arrow);
            column.Children.Add(pill);
            column.Children.Add(side);
            column.Children.Add(sideLeft);
            if (AscensionArt.On)
            {
                // « ASCENSION », LOT 2 (25/11 au soir) : une PLAQUE bleu nuit à double filet — bordure d'or,
                // second filet en dedans, arête haute dorée, quatre losanges à cheval sur les angles — et
                // une pointe en losange vers ce qu'elle désigne. Le texte est mis en forme par TipText :
                // titre facultatif, raccourci en cartouche.
                var night = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative) };
                night.GradientStops.Add(new GradientStop(Color.Parse("#F50E2034"), 0));
                night.GradientStops.Add(new GradientStop(Color.Parse("#F5040E18"), 1));
                var rim = new SolidColorBrush(AscensionArt.WithAlpha(AscensionArt.Gold, 0.55));
                var tipInk = new SolidColorBrush(Color.Parse("#0D1E31"));
                var tipRim = new SolidColorBrush(AscensionArt.WithAlpha(AscensionArt.Gold, 0.65));
                pill.ClearValue(Border.BackgroundProperty);
                pill.ClearValue(Border.CornerRadiusProperty);
                pill.Background = night;
                pill.CornerRadius = new CornerRadius(0);
                Skin.KeepCorners(pill);
                pill.BorderBrush = rim;
                pill.BorderThickness = new Thickness(1);
                pill.Padding = new Thickness(4, 3, 4, 3);
                pill.BoxShadow = BoxShadows.Parse("inset 0 0 0 3 #010A13, inset 0 0 0 4 #29C89B3C, 0 3 8 0 #99000000");
                pill.Tag = "tip-plate";
                presenter.ClearValue(ContentPresenter.ContentProperty);
                presenter.Bind(ContentPresenter.ContentProperty, new TemplateBinding(ContentControl.ContentProperty) { Converter = new Avalonia.Data.Converters.FuncValueConverter<object, object>(TipText.Build) }, BindingPriority.Template);
                arrow.ClearValue(Shape.FillProperty);
                arrow.Data = Geometry.Parse("M0,6.5 L6,0.5 L12,6.5");
                arrow.Height = 7;
                arrow.Fill = tipInk;
                arrow.Stroke = tipRim;
                arrow.StrokeThickness = 1;
                arrow.Margin = new Thickness(14, 0, 0, -1);
                arrow.ZIndex = 1;
                side.ClearValue(Shape.FillProperty);
                side.Data = Geometry.Parse("M0.5,0 L6.5,6 L0.5,12");
                side.Width = 7;
                side.Fill = tipInk;
                side.Stroke = tipRim;
                side.StrokeThickness = 1;
                side.Margin = new Thickness(-1, 0, 0, 0);
                side.ZIndex = 1;
                sideLeft.ClearValue(Shape.FillProperty);
                sideLeft.Data = Geometry.Parse("M6.5,0 L0.5,6 L6.5,12");
                sideLeft.Width = 7;
                sideLeft.Fill = tipInk;
                sideLeft.Stroke = tipRim;
                sideLeft.StrokeThickness = 1;
                sideLeft.Margin = new Thickness(0, 0, -1, 0);
                sideLeft.ZIndex = 1;
                var ornaments = new TipOrnaments();
                Grid.SetRow(ornaments, 1);
                Grid.SetColumn(ornaments, 1);
                column.Children.Add(ornaments);
                column.Margin = new Thickness(TipShadowRoom, 0, TipShadowRoom, TipShadowRoom + 4);
            }
            else if (Skin.Museum)
            {
                // Skins « Museum » (25/11, Rémi) : une légère ombre portée sous la bulle, pour qu'elle
                // se lise sur n'importe quel fond. La marge lui laisse la place dans la fenêtre de la bulle.
                pill.BoxShadow = BoxShadows.Parse("0 2 7 0 #73000000");
                column.Margin = new Thickness(TipShadowRoom, 0, TipShadowRoom, TipShadowRoom + 3);
            }
            arrow.RegisterInNameScope(scope);
            side.RegisterInNameScope(scope);
            sideLeft.RegisterInNameScope(scope);
            pill.RegisterInNameScope(scope);
            presenter.RegisterInNameScope(scope);
            // La flèche vise le CENTRE du contrôle survolé (28/09 soir : à
            // 14 px fixes, elle pointait le bouton voisin dès que la bulle
            // dépassait le bouton — Avalonia centre la bulle dessous, et la
            // fait glisser au bord de l'écran). Recalculé à chaque passe de
            // mise en page de la bulle ; sans changement, rien n'est reposé.
            parent.LayoutUpdated += delegate { AimArrow(parent, arrow, side, sideLeft, pill); };
            return column;
        }

        /// <summary>La place laissée à l'ombre d'une infobulle, de chaque côté (skins « Museum »).</summary>
        internal const double TipShadowRoom = 7;

        /// <summary>Pose la flèche de l'infobulle sous le milieu du contrôle
        /// qu'elle décrit : la cible est le PlacementTarget du Popup qui
        /// porte la bulle (parent logique de son PopupRoot), l'écart se lit
        /// en pixels d'écran puis revient en unités logiques.</summary>
        private static void AimArrow(TemplatedControl tip, Path arrow, Path side, Path sideLeft, Border pill)
        {
            // Le Popup qui porte la bulle : parent logique de sa fenêtre (PopupRoot) — ou de son hôte
            // posé dans la fenêtre elle-même, là où le système n'ouvre pas de fenêtre de bulle (la
            // sonde sans écran, 25/11) : on remonte les parents logiques, quel que soit l'hôte.
            Popup popup = null;
            for (var parent = ((ILogical)tip).LogicalParent; parent != null && popup == null; parent = parent.LogicalParent) popup = parent as Popup;
            var root = TopLevel.GetTopLevel(tip);
            if (root == null) return;
            var target = popup != null ? popup.PlacementTarget : null;
            if (target == null || !target.IsAttachedToVisualTree() || pill.Bounds.Width <= 0) return;
            // Posée à gauche (ToolTip.Placement = Left sur la cible) : la flèche de côté, centrée
            // en hauteur comme Avalonia centre la bulle sur sa cible ; rien d'autre à viser.
            // Posée à droite (02/12) : la flèche de côté en miroir, devant la pilule.
            var left = ToolTip.GetPlacement(target) == PlacementMode.Left;
            var right = ToolTip.GetPlacement(target) == PlacementMode.Right;
            if (side.IsVisible != left) side.IsVisible = left;
            if (sideLeft.IsVisible != right) sideLeft.IsVisible = right;
            if (arrow.IsVisible == (left || right)) arrow.IsVisible = !(left || right);
            if (left || right) return;
            PixelPoint targetCenter, tipOrigin, tipProbe;
            try
            {
                targetCenter = target.PointToScreen(new Point(target.Bounds.Width / 2, 0));
                tipOrigin = tip.PointToScreen(new Point(0, 0));
                tipProbe = tip.PointToScreen(new Point(100, 0));
            }
            catch (Exception) { return; } // fenêtre en cours de fermeture
            // L'unité de PointToScreen n'est pas la même partout : pixels
            // physiques sur Windows (RenderScaling fois les unités logiques),
            // POINTS sur macOS — où diviser par RenderScaling (2 sur Retina)
            // posait la flèche à mi-chemin, et la bulle semblait pointer
            // n'importe où (retour de Rémi, 07/10). Le facteur se MESURE :
            // cent unités logiques de la bulle, converties, donnent l'écart
            // d'écran correspondant, quel que soit le système.
            var scale = (tipProbe.X - tipOrigin.X) / 100.0;
            if (scale <= 0) scale = root.RenderScaling > 0 ? root.RenderScaling : 1;
            var shell = arrow.Parent as Control; // la marge laissée à l'ombre décale le repère
            var x = (targetCenter.X - tipOrigin.X) / scale - arrow.Width / 2 - (shell == null ? 0 : shell.Margin.Left);
            var max = pill.Bounds.Width - arrow.Width - 6;
            if (x > max) x = max;
            if (x < 6) x = 6;
            if (Math.Abs(arrow.Margin.Left - x) < 0.5) return;
            arrow.Margin = new Thickness(x, 0, 0, arrow.Margin.Bottom);
        }

        /// <summary>Le bouton radio : le même visage que la case — un rond
        /// (Box) et un point (Dot, caché tant que le bouton n'est pas choisi),
        /// le libellé. Mêmes règles : aucune valeur locale sur ce que les
        /// styles d'état changent (28/09, le gabarit Simple n'affichait pas
        /// le choix, comme la case avant le 27/09).</summary>
        private static Control RadioFace(TemplatedControl parent, INameScope scope)
        {
            var dot = new Ellipse
            {
                Name = "Dot",
                Width = 6,
                Height = 6,
                Fill = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var box = new Border
            {
                Name = "Box",
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = dot
            };
            var presenter = new ContentPresenter
            {
                Name = "Label",
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            presenter.Bind(ContentPresenter.ContentProperty, new TemplateBinding(ContentControl.ContentProperty), BindingPriority.Template);
            presenter.Bind(ContentPresenter.ContentTemplateProperty, new TemplateBinding(ContentControl.ContentTemplateProperty), BindingPriority.Template);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
            row.Children.Add(box);
            row.Children.Add(presenter);
            dot.RegisterInNameScope(scope);
            box.RegisterInNameScope(scope);
            presenter.RegisterInNameScope(scope);
            return row;
        }

        /// <summary>La barre de défilement : une piste transparente qui
        /// porte un Track (boutons de page invisibles, pouce arrondi). Les
        /// bornes, la fenêtre et la valeur suivent la barre (liaisons de
        /// gabarit, la valeur dans les deux sens).</summary>
        private static Control ScrollBarFace(INameScope scope, bool vertical)
        {
            var thumb = new Thumb
            {
                Name = "thumb",
                Template = new FuncControlTemplate<Thumb>(ThumbFace)
            };
            var track = new Track
            {
                Name = "PART_Track",
                Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal,
                IsDirectionReversed = vertical,
                Thumb = thumb,
                DecreaseButton = PageButton("PART_PageUpButton"),
                IncreaseButton = PageButton("PART_PageDownButton")
            };
            track.Bind(Track.MinimumProperty, new TemplateBinding(RangeBase.MinimumProperty), BindingPriority.Template);
            track.Bind(Track.MaximumProperty, new TemplateBinding(RangeBase.MaximumProperty), BindingPriority.Template);
            track.Bind(Track.ViewportSizeProperty, new TemplateBinding(ScrollBar.ViewportSizeProperty), BindingPriority.Template);
            track.Bind(Track.ValueProperty, new TemplateBinding(RangeBase.ValueProperty) { Mode = BindingMode.TwoWay }, BindingPriority.Template);
            var host = new Border { Name = "Rail", Background = Brushes.Transparent, Child = track };
            host.Bind(Border.BackgroundProperty, new TemplateBinding(TemplatedControl.BackgroundProperty), BindingPriority.Template);
            thumb.RegisterInNameScope(scope);
            track.RegisterInNameScope(scope);
            host.RegisterInNameScope(scope);
            return host;
        }

        /// <summary>Le pouce : un rectangle arrondi dans la couleur du contrôle,
        /// 2 px d'air tout autour.</summary>
        private static Control ThumbFace(TemplatedControl parent, INameScope scope)
        {
            var face = new Border { CornerRadius = new CornerRadius((ScrollBarSize - 4) / 2), Margin = new Thickness(2) };
            face.Bind(Border.BackgroundProperty, new TemplateBinding(TemplatedControl.BackgroundProperty), BindingPriority.Template);
            return face;
        }

        /// <summary>Le bouton de page (clic sur la piste hors du pouce) :
        /// invisible, mais il répond.</summary>
        private static RepeatButton PageButton(string name)
        {
            var button = new RepeatButton
            {
                Name = name,
                Focusable = false,
                Background = Brushes.Transparent,
                Template = new FuncControlTemplate<RepeatButton>(delegate(RepeatButton parent, INameScope scope)
                {
                    return new Border { Background = Brushes.Transparent };
                })
            };
            return button;
        }

        private static Style Style(System.Func<Selector, Selector> selector, params Setter[] setters)
        {
            var style = new Style(selector);
            foreach (var setter in setters) style.Setters.Add(setter);
            return style;
        }
    }
}
