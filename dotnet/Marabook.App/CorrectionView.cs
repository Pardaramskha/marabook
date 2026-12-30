using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Les couleurs des trois niveaux (2.2.0) : une seule table, pour la page, le panneau et les ondulés.
    /// Elles viennent de Chrome : elles suivent le thème et les skins.</summary>
    internal static class ProofLevels
    {
        public static IBrush Brush(ProofLevel level)
        {
            switch (level)
            {
                case ProofLevel.Fault: return Chrome.Danger;
                case ProofLevel.Verify: return Chrome.Accent;
                case ProofLevel.Style: return Chrome.Ok;
                default: return Chrome.SoftText;
            }
        }
    }

    /// <summary>LA PAGE « CORRECTION » (2.2.0, lot 1), section Outils de la Pile — pour l'heure, ses RÉGLAGES :
    /// l'unique endroit où se règle ce que Marabook relève, et à quel niveau. Elle remplace la fenêtre
    /// « Options du correcteur », le bloc Grammaire des Préférences et la norme de dialogue de la fenêtre
    /// typographique. Le ruban, le panneau et les Préférences y mènent.
    ///
    /// Elle édite LE profil en vigueur : celui du projet s'il a le sien, sinon celui de l'application. Chaque
    /// geste s'applique aussitôt. L'ouvrir ne modifie rien : le projet ne devient pas « modifié ».</summary>
    public class CorrectionView : DockPanel
    {
        public const string Icon = "text-a-underline-bold";

        private Project _project;
        private bool _loading;
        private readonly ComboBox _profiles;
        private readonly CheckBox _own;
        private readonly StackPanel _families, _quote, _house, _detail, _fine;
        private readonly TextBox _fineSearch;
        private readonly TextBlock _scope;
        private readonly List<ProofProfile> _choices = new List<ProofProfile>();

        /// <summary>Un réglage a changé : la coquille relance le correcteur.</summary>
        public Action ProofingChanged;
        /// <summary>Le profil DU PROJET a changé : à marquer « modifié ».</summary>
        public Action ProjectChanged;
        /// <summary>Demander un nom (« Enregistrer sous… ») : titre, valeur proposée → nom ou null.</summary>
        public Func<string, string, System.Threading.Tasks.Task<string>> AskName;

        // ---- sonde
        internal ComboBox ProfilesForProbe { get { return _profiles; } }
        internal CheckBox OwnForProbe { get { return _own; } }
        internal string ScopeForProbe { get { return _scope.Text; } }
        internal ProofProfile ProfileForProbe { get { return Profile; } }
        internal void SetCommonWordsForProbe(string text) { Apply(delegate(ProofProfile p) { p.CommonWords = ProofProfile.ParseCommonWords(text); }); Refresh(); }
        internal void SetLevelForProbe(ProofFamily family, ProofLevel level) { Apply(delegate(ProofProfile p) { p.SetLevel(family, level); }); Refresh(); }
        internal void SetQuoteForProbe(DialogueQuote quote) { Apply(delegate(ProofProfile p) { p.Quote = quote; }); Refresh(); }
        internal void ChooseForProbe(string id) { Choose(id); }
        internal void SaveAsForProbe(string name) { SaveAs(name); }
        internal void SearchFineForProbe(string text) { _fineSearch.Text = text; BuildFine(); }
        internal int FineShownForProbe { get { var n = 0; foreach (var child in _fine.Children) if (child is CheckBox) n++; return n; } }

        private ProofProfile Profile { get { return AppSettings.EffectiveCorrection; } }

        public CorrectionView()
        {
            Skin.Ground(this);
            Tag = "correction-page";

            var head = new DockPanel { Margin = new Thickness(28, 20, 28, 0) };
            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            tools.Children.Add(new TextBlock { Text = "Profil de correction", Foreground = Chrome.Ink, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            _profiles = new ComboBox { MinWidth = 220, Tag = "correction-profiles", VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(_profiles, "Un profil règle d'un coup ce que Marabook relève, et à quel niveau");
            _profiles.SelectionChanged += delegate
            {
                if (_loading) return;
                var index = _profiles.SelectedIndex;
                if (index >= 0 && index < _choices.Count && _choices[index] != null) Choose(_choices[index]);
            };
            tools.Children.Add(_profiles);
            var saveAs = Buttons.Text("Enregistrer sous…", "Garder ces réglages sous un nom, pour les retrouver dans vos autres projets", Buttons.Bar, Buttons.Look.Outline);
            saveAs.Tag = "correction-save-as";
            saveAs.Margin = new Thickness(8, 0, 0, 0);
            saveAs.Click += async delegate
            {
                if (AskName == null) return;
                var name = await AskName("Enregistrer le profil de correction", IsNamed(Profile) ? Profile.Name : "");
                if (!string.IsNullOrWhiteSpace(name)) SaveAs(name.Trim());
            };
            tools.Children.Add(saveAs);
            SetDock(tools, Dock.Right);
            head.Children.Add(tools);
            var titles = new StackPanel();
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Icons.Make(Icon, 22, Chrome.Ink);
            icon.Margin = new Thickness(0, 0, 10, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(icon);
            titleRow.Children.Add(new TextBlock { Text = "Réglages de correction", FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            titles.Children.Add(titleRow);
            titles.Children.Add(new TextBlock
            {
                Text = "Les mêmes partout : le ruban, le panneau et les Préférences ouvrent cette page.",
                Foreground = Chrome.SoftText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            _own = new CheckBox { Content = "Ce projet a ses propres réglages", Tag = "correction-own", Margin = new Thickness(0, 8, 0, 0) };
            ToolTip.SetTip(_own, "Coché : ces réglages s'enregistrent dans le projet et le suivent partout.\nDécoché : le projet suit les réglages de Marabook, communs à vos projets.");
            _own.IsCheckedChanged += delegate { if (!_loading) SetOwn(_own.IsChecked == true); };
            titles.Children.Add(_own);
            _scope = new TextBlock { Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), Tag = "correction-scope" };
            titles.Children.Add(_scope);
            head.Children.Add(titles);
            SetDock(head, Dock.Top);
            Children.Add(head);
            var rule = new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(28, 12, 28, 0) };
            SetDock(rule, Dock.Top);
            Children.Add(rule);

            // Deux colonnes, qui passent l'une sous l'autre quand la page est étroite.
            var columns = new WrapPanel { Margin = new Thickness(20, 8, 20, 24) };
            var left = new StackPanel { Width = 600 };
            var right = new StackPanel { Width = 440 };

            _families = new StackPanel();
            left.Children.Add(Card("Ce que je relève, et à quel niveau", _families));
            _detail = new StackPanel();
            left.Children.Add(Card("Détail du style, du familier et des néologismes", _detail));

            _quote = new StackPanel();
            right.Children.Add(Card("Dernière réplique avec incise", _quote));
            _house = new StackPanel();
            right.Children.Add(Card("Usages de la maison", _house));
            _fine = new StackPanel { Tag = "correction-fine" };
            _fineSearch = new TextBox { Watermark = "Chercher un réglage…", Margin = new Thickness(0, 0, 0, 6), Tag = "correction-fine-search" };
            _fineSearch.TextChanged += delegate { if (!_loading) BuildFine(); };
            var fineBody = new StackPanel();
            fineBody.Children.Add(new TextBlock
            {
                Text = "Les réglages de Grammalecte, sous leurs noms. Ceux marqués « couvert par Marabook » sont éteints parce qu'un vérificateur de Marabook tient déjà ce terrain.",
                Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
            });
            fineBody.Children.Add(_fineSearch);
            fineBody.Children.Add(_fine);
            var expander = new Expander
            {
                Header = new TextBlock { Text = "Réglages fins de Grammalecte", FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink },
                Content = fineBody,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(8, 8, 8, 8),
                Tag = "correction-fine-fold"
            };
            right.Children.Add(expander);

            columns.Children.Add(left);
            columns.Children.Add(right);
            Children.Add(new ScrollViewer { Content = columns, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        }

        private static Control Card(string title, Control body)
        {
            var panel = new StackPanel();
            panel.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Chrome.Ink, Margin = new Thickness(0, 0, 0, 10) });
            panel.Children.Add(body);
            return new Border
            {
                Background = Chrome.RaisedBg,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = Skin.Corner(8),
                Padding = new Thickness(18, 16, 18, 14),
                Margin = new Thickness(8),
                Child = panel
            };
        }

        /// <summary>La page s'ouvre sur le projet (ou sans projet) : elle LIT, elle ne modifie rien.</summary>
        public void Load(Project project)
        {
            _project = project;
            Refresh();
        }

        public void Refresh()
        {
            _loading = true;
            try
            {
                var own = _project != null && _project.ProofProfile != null;
                _own.IsVisible = _project != null;
                _own.IsChecked = own;
                _scope.Text = _project == null ? "Aucun projet ouvert : vous réglez Marabook, pour tous vos projets."
                    : own ? "Ces réglages sont ceux de ce projet. Ils s'enregistrent avec lui."
                    : "Ce projet suit les réglages de Marabook, communs à tous vos projets.";
                BuildProfiles();
                BuildFamilies();
                BuildDetail();
                BuildQuote();
                BuildHouse();
                BuildFine();
            }
            finally { _loading = false; }
        }

        // ---- le profil ---------------------------------------------------------------------------------------

        private static List<ProofProfile> Named()
        {
            var list = ProofProfile.BuiltIn();
            foreach (var saved in AppSettings.CorrectionProfiles) list.Add(saved);
            return list;
        }

        private static ProofProfile NamedLike(ProofProfile profile)
        {
            foreach (var named in Named())
                if (named.Id == profile.Id && named.SameSettings(profile)) return named;
            return null;
        }

        private static bool IsNamed(ProofProfile profile)
        {
            foreach (var named in Named())
                if (named.Id == profile.Id) return true;
            return false;
        }

        private void BuildProfiles()
        {
            _choices.Clear();
            var labels = new List<string>();
            var current = Profile;
            var match = NamedLike(current);
            var selected = -1;
            if (match == null)
            {
                // Des réglages qui ne sont (plus) ceux d'aucun profil nommé : leur nom, et « modifié » s'il en vient.
                _choices.Add(null);
                labels.Add(IsNamed(current) ? current.Name + " (modifié)" : current.Name);
                selected = 0;
            }
            foreach (var named in Named())
            {
                if (match != null && named.Id == match.Id) selected = _choices.Count;
                _choices.Add(named);
                labels.Add(named.Name);
            }
            _profiles.ItemsSource = labels;
            _profiles.SelectedIndex = selected;
        }

        private void Choose(string id)
        {
            foreach (var named in Named())
                if (named.Id == id) { Choose(named); return; }
        }

        /// <summary>Prendre un profil : ses réglages remplacent ceux en vigueur. Les listes de l'auteur (règles
        /// tues, mots ignorés, dictionnaire) ne sont pas dans le profil : elles ne bougent pas.</summary>
        private void Choose(ProofProfile named)
        {
            var copy = named.Clone();
            if (_project != null && _project.ProofProfile != null)
            {
                _project.ProofProfile = copy;
                AppSettings.ProjectCorrection = copy;
            }
            else AppSettings.AppCorrection = copy;
            Committed();
        }

        private void SaveAs(string name)
        {
            var saved = Profile.Clone();
            saved.Name = name;
            saved.Id = "perso-" + name.ToLowerInvariant();
            // Un profil d'office ne se remplace pas : un nom identique donne un profil à l'auteur, à côté.
            AppSettings.CorrectionProfiles.RemoveAll(delegate(ProofProfile known) { return known.Id == saved.Id; });
            AppSettings.CorrectionProfiles.Add(saved);
            Profile.Id = saved.Id;
            Profile.Name = saved.Name;
            Committed();
        }

        private void SetOwn(bool own)
        {
            if (_project == null) return;
            if (own == (_project.ProofProfile != null)) return;
            // Cocher : le projet part des réglages qu'il suivait. Décocher : il les suit de nouveau.
            _project.ProofProfile = own ? AppSettings.AppCorrection.Clone() : null;
            AppSettings.ProjectCorrection = _project.ProofProfile;
            if (ProjectChanged != null) ProjectChanged();
            AppSettings.Save();
            if (ProofingChanged != null) ProofingChanged();
            Refresh();
        }

        /// <summary>Un geste de la page : le réglage change, s'enregistre, le correcteur repart. La page ne
        /// reconstruit PAS le contrôle qu'on vient de toucher (il perdrait le clavier) : seulement ce qui en dépend.</summary>
        private void Apply(Action<ProofProfile> change) { Apply(change, false); }

        private void Apply(Action<ProofProfile> change, bool levels)
        {
            change(Profile);
            if (_project != null && _project.ProofProfile != null) { if (ProjectChanged != null) ProjectChanged(); }
            AppSettings.Save();
            if (ProofingChanged != null) ProofingChanged();
            _loading = true;
            try
            {
                BuildProfiles();
                if (levels) { BuildDetail(); BuildFine(); }
            }
            finally { _loading = false; }
        }

        /// <summary>Un réglage vient de changer : il s'enregistre là où vit le profil, et le correcteur repart.</summary>
        private void Committed()
        {
            if (_project != null && _project.ProofProfile != null) { if (ProjectChanged != null) ProjectChanged(); }
            AppSettings.Save(); // le profil de l'application, et les profils enregistrés
            if (ProofingChanged != null) ProofingChanged();
            Refresh();
        }

        // ---- les familles ------------------------------------------------------------------------------------

        private void BuildFamilies()
        {
            _families.Children.Clear();
            var levels = new[] { ProofLevel.Fault, ProofLevel.Verify, ProofLevel.Style, ProofLevel.None };
            var header = Row();
            header.Children.Add(new TextBlock { Text = "Famille", Foreground = Chrome.SoftText });
            for (var i = 0; i < levels.Length; i++)
            {
                var label = new TextBlock { Text = ProofProfile.LevelLabel(levels[i]), Foreground = ProofLevels.Brush(levels[i]), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
                Grid.SetColumn(label, i + 1);
                header.Children.Add(label);
            }
            _families.Children.Add(header);
            foreach (var family in ProofProfile.Families)
            {
                _families.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 6, 0, 6) });
                var row = Row();
                row.Children.Add(new TextBlock { Text = ProofProfile.FamilyLabel(family), Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                var allowed = ProofProfile.LevelsFor(family);
                for (var i = 0; i < levels.Length; i++)
                {
                    if (Array.IndexOf(allowed, levels[i]) < 0) continue;
                    var familyRef = family;
                    var levelRef = levels[i];
                    var radio = new RadioButton
                    {
                        GroupName = "correction-" + family,
                        IsChecked = Profile.Level(family) == levelRef,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Tag = "correction-level-" + family + "-" + levelRef
                    };
                    // Le nom lu par un lecteur d'écran : la famille et le niveau, pas un bouton muet.
                    Avalonia.Automation.AutomationProperties.SetName(radio, ProofProfile.FamilyLabel(family) + " : " + ProofProfile.LevelLabel(levelRef));
                    ToolTip.SetTip(radio, ProofProfile.FamilyLabel(family) + " : " + ProofProfile.LevelLabel(levelRef));
                    radio.IsCheckedChanged += delegate
                    {
                        if (_loading || radio.IsChecked != true) return;
                        Apply(delegate(ProofProfile p) { p.SetLevel(familyRef, levelRef); }, true);
                    };
                    Grid.SetColumn(radio, i + 1);
                    row.Children.Add(radio);
                }
                _families.Children.Add(row);
            }
        }

        private static Grid Row()
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var i = 0; i < 4; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
            return row;
        }

        // ---- le détail ---------------------------------------------------------------------------------------

        private CheckBox Sub(string label, string detail, string sub, bool familyOn)
        {
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = label, Foreground = Chrome.Ink });
            content.Children.Add(new TextBlock { Text = detail, Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 500, HorizontalAlignment = HorizontalAlignment.Left });
            var box = new CheckBox { Content = content, IsChecked = !Profile.IsOff(sub), IsEnabled = familyOn, Margin = new Thickness(0, 3, 0, 3), Tag = "correction-sub-" + sub };
            if (!familyOn) ToolTip.SetTip(box, "La famille est à « Rien » : choisissez « Style » dans le tableau pour la relever");
            box.IsCheckedChanged += delegate
            {
                if (_loading) return;
                var on = box.IsChecked == true;
                Apply(delegate(ProofProfile p) { p.SetOff(sub, !on); });
            };
            return box;
        }

        private void BuildDetail()
        {
            _detail.Children.Clear();
            var style = Profile.StyleOn;
            _detail.Children.Add(Sub("Répétitions", "Un mot qui revient trop vite après son dernier emploi (cheval et chevaux comptent pour un). On regarde en arrière sur ce nombre de mots, tous comptés :", ProofProfile.SubRepetitions, style));
            var radius = new TextBox { Text = Profile.RepetitionRadius.ToString(), Width = 70, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(28, 0, 0, 4), IsEnabled = style, Tag = "correction-radius" };
            ToolTip.SetTip(radius, "Entre 20 et 500 mots du texte, petits mots compris — 40 convient au roman");
            radius.LostFocus += delegate
            {
                int value;
                if (!int.TryParse((radius.Text ?? "").Trim(), out value)) value = Profile.RepetitionRadius;
                value = ProofProfile.ClampRadius(value);
                if (value == Profile.RepetitionRadius) { radius.Text = value.ToString(); return; }
                Apply(delegate(ProofProfile p) { p.RepetitionRadius = value; });
            };
            _detail.Children.Add(radius);
            _detail.Children.Add(new TextBlock
            {
                Text = "Les noms des fiches et les noms propres du dictionnaire du projet ne sont jamais signalés. Ces mots très courants non plus (videz la liste pour tout signaler) :",
                Foreground = Chrome.SoftText, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 500, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(28, 2, 0, 2)
            });
            var common = new TextBox
            {
                Text = string.Join(", ", Profile.CommonWords.ToArray()),
                TextWrapping = TextWrapping.Wrap, MinHeight = 44, Margin = new Thickness(28, 0, 0, 2),
                IsEnabled = style && !Profile.IsOff(ProofProfile.SubRepetitions), Tag = "correction-common-words"
            };
            ToolTip.SetTip(common, "Les mots que les répétitions laissent passer, séparés par des virgules");
            common.LostFocus += delegate
            {
                var list = ProofProfile.ParseCommonWords(common.Text);
                if (string.Join(",", list.ToArray()) == string.Join(",", Profile.CommonWords.ToArray())) return;
                Apply(delegate(ProofProfile p) { p.CommonWords = list; });
            };
            _detail.Children.Add(common);
            var restore = Buttons.Text("Liste d'origine", "Remettre la liste des mots courants livrée avec Marabook", Buttons.Bar, Buttons.Look.Outline);
            restore.Tag = "correction-common-reset";
            restore.HorizontalAlignment = HorizontalAlignment.Left;
            restore.Margin = new Thickness(28, 0, 0, 6);
            restore.IsEnabled = common.IsEnabled && string.Join(",", Profile.CommonWords.ToArray()) != string.Join(",", ProofProfile.DefaultCommonWords);
            restore.Click += delegate { Apply(delegate(ProofProfile p) { p.CommonWords = new List<string>(ProofProfile.DefaultCommonWords); }); };
            _detail.Children.Add(restore);
            _detail.Children.Add(Sub("Adverbes en -ment", "Les mots comme « rapidement » ou « vraiment » : souvent, un verbe plus précis fait mieux.", ProofProfile.SubAdverbs, style));
            _detail.Children.Add(Sub("Verbes ternes", "Les verbes passe-partout qu'un verbe plus imagé peut remplacer. Leurs infinitifs, séparés par des virgules :", ProofProfile.SubDullVerbs, style));
            var verbs = new TextBox
            {
                Text = Correction.Grammalecte.StyleChecker.JoinDullVerbs(Profile.DullVerbs),
                TextWrapping = TextWrapping.Wrap, MinHeight = 44, Margin = new Thickness(28, 0, 0, 4),
                IsEnabled = style && !Profile.IsOff(ProofProfile.SubDullVerbs), Tag = "correction-dull-verbs"
            };
            verbs.LostFocus += delegate
            {
                var list = Correction.Grammalecte.StyleChecker.ParseDullVerbs(verbs.Text);
                if (list.Count == 0) list = new List<string>(Correction.Grammalecte.StyleChecker.DefaultDullVerbs);
                if (Correction.Grammalecte.StyleChecker.JoinDullVerbs(list) == Correction.Grammalecte.StyleChecker.JoinDullVerbs(Profile.DullVerbs)) return;
                Apply(delegate(ProofProfile p) { p.DullVerbs = list; });
            };
            _detail.Children.Add(verbs);
            _detail.Children.Add(Sub("Verbes de dialogue", "Le même verbe qui revient dans les incises (« dit-il », « répondit-elle »…) à quelques répliques d'écart.", ProofProfile.SubDialogueVerbs, style));
            _detail.Children.Add(new Border { Height = 1, Background = Chrome.Border, Margin = new Thickness(0, 6, 0, 6) });
            var familiar = Profile.Level(ProofFamily.Familiar) != ProofLevel.None;
            _detail.Children.Add(Sub("Familier", "Les élisions et contractions de l'oral (« y’a », « t’as », « p’tit ») : relevées à part, jamais comme des fautes.", ProofProfile.SubFamiliar, familiar));
            _detail.Children.Add(Sub("Néologismes", "Les mots inconnus mais bien construits (gouverneuse, -able, -mancie, préfixes…) : relevés à part, au lieu d'une faute.", ProofProfile.SubNeologisms, familiar));
        }

        // ---- la dernière réplique ----------------------------------------------------------------------------

        private void BuildQuote()
        {
            _quote.Children.Clear();
            _quote.Children.Add(QuoteRadio(DialogueQuote.Before, "Guillemet avant l'incise", "— Je viens, » dit-il."));
            _quote.Children.Add(QuoteRadio(DialogueQuote.After, "Guillemet après l'incise", "— Je viens, dit-il. »"));
            _quote.Children.Add(QuoteRadio(DialogueQuote.None, "Ne rien relever", null));
        }

        private RadioButton QuoteRadio(DialogueQuote quote, string label, string sample)
        {
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = label, Foreground = Chrome.Ink });
            if (sample != null) content.Children.Add(new TextBlock { Text = sample, Foreground = Chrome.Ink, FontFamily = new FontFamily("Georgia, Times New Roman, serif"), FontSize = 16 });
            var radio = new RadioButton { GroupName = "correction-quote", Content = content, IsChecked = Profile.Quote == quote, Margin = new Thickness(0, 3, 0, 5), Tag = "correction-quote-" + quote };
            radio.IsCheckedChanged += delegate
            {
                if (_loading || radio.IsChecked != true) return;
                Apply(delegate(ProofProfile p) { p.Quote = quote; });
            };
            return radio;
        }

        // ---- les usages de la maison -------------------------------------------------------------------------

        private void BuildHouse()
        {
            _house.Children.Clear();
            // Deux choix seulement : ce sont les deux que le correcteur sait tenir aujourd'hui (les règles
            // d'écriture épicène de Grammalecte proposent le point médian, ou se taisent). Les accents de 1990
            // n'ont pas de ligne : rien, dans les dictionnaires embarqués, ne distingue les deux graphies —
            // un réglage sans effet ne se livre pas (Rémi, 30/12).
            var row = new DockPanel();
            var combo = new ComboBox { MinWidth = 200, Tag = "correction-inclusive", ItemsSource = new[] { "Point médian : prêt·es", "Ne rien proposer" } };
            combo.SelectedIndex = Profile.Inclusive == InclusiveWriting.MiddleDot ? 0 : 1;
            ToolTip.SetTip(combo, "Point médian : devant une autre forme d'écriture inclusive, Marabook propose le point médian.\nNe rien proposer : Marabook laisse l'écriture inclusive comme vous l'écrivez.");
            combo.SelectionChanged += delegate
            {
                if (_loading) return;
                var value = combo.SelectedIndex == 0 ? InclusiveWriting.MiddleDot : InclusiveWriting.Absent;
                if (value == Profile.Inclusive) return;
                Apply(delegate(ProofProfile p) { p.Inclusive = value; });
            };
            SetDock(combo, Dock.Right);
            row.Children.Add(combo);
            row.Children.Add(new TextBlock { Text = "Écriture inclusive", Foreground = Chrome.Ink, VerticalAlignment = VerticalAlignment.Center });
            _house.Children.Add(row);
        }

        // ---- les réglages fins de Grammalecte ----------------------------------------------------------------

        private void BuildFine()
        {
            _fine.Children.Clear();
            var needle = FrenchTokenizer.Fold((_fineSearch.Text ?? "").Trim());
            string group = null;
            var shown = 0;
            foreach (var option in Correction.Grammalecte.GrammalecteOptions.Catalog)
            {
                // L'écriture épicène se règle plus haut, dans les usages de la maison : une option, un endroit.
                if (option.Name == "eepi") continue;
                if (needle.Length > 0 && FrenchTokenizer.Fold(option.Label + " " + option.Name + " " + option.Group).IndexOf(needle, StringComparison.Ordinal) < 0) continue;
                if (option.Group != group)
                {
                    group = option.Group;
                    _fine.Children.Add(new TextBlock { Text = group, Foreground = Chrome.SoftText, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2) });
                }
                var optionRef = option;
                var typographic = Correction.Grammalecte.GrammalecteOptions.IsTypography(option.Name);
                // La valeur en vigueur : le choix de l'auteur, sinon celle de Marabook — une règle typographique
                // est allumée d'office quand la famille Typographie est relevée, et se décoche comme les autres.
                bool chosen;
                var value = Profile.GrammarOptions.TryGetValue(option.Name, out chosen) ? chosen
                    : typographic ? Profile.TypographyOn : option.MarabookDefault;
                var familyOn = typographic ? Profile.TypographyOn : Profile.GrammarOn;
                var check = new CheckBox
                {
                    Content = option.Label + " (" + option.Name + ")" + (option.OverriddenByPolicy ? " — couvert par Marabook" : ""),
                    IsChecked = value && familyOn,
                    IsEnabled = familyOn,
                    Margin = new Thickness(0, 3, 0, 0),
                    Tag = "correction-fine-" + option.Name
                };
                if (!familyOn) ToolTip.SetTip(check, "La famille « " + (typographic ? "Typographie" : "Grammaire") + " » est à « Rien » : ce réglage n'a pas d'effet tant qu'elle n'est pas relevée");
                check.IsCheckedChanged += delegate
                {
                    if (_loading) return;
                    var wanted = check.IsChecked == true;
                    var byDefault = typographic ? Profile.TypographyOn : optionRef.MarabookDefault;
                    Apply(delegate(ProofProfile p)
                    {
                        if (wanted == byDefault) p.GrammarOptions.Remove(optionRef.Name);
                        else p.GrammarOptions[optionRef.Name] = wanted;
                    });
                };
                _fine.Children.Add(check);
                shown++;
            }
            if (shown == 0)
                _fine.Children.Add(new TextBlock { Text = "Aucun réglage ne porte ce nom.", Foreground = Chrome.SoftText, Margin = new Thickness(0, 6, 0, 0) });
        }
    }
}
