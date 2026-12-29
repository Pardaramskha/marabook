using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Ce que la fenêtre Avalonia a EN PLUS de la fenêtre WPF portée
    /// (P1, conservé en P3) : les options de lancement (--demo, --probe,
    /// --capture, --prefs, --lab, --settings), le projet d'exemple en
    /// mémoire, la capture PNG, la fenêtre de diagnostic, et les accès que la
    /// sonde (Probes.cs) prend sur la fenêtre.</summary>
    public partial class MainWindow
    {
        private Launch _launch = new Launch();

        /// <summary>MARABOOK_TRACE=1 : la sélection et l'ouverture des vues s'écrivent sur la console (sondes).</summary>
        private static readonly bool Trace = Environment.GetEnvironmentVariable("MARABOOK_TRACE") == "1";

        public MainWindow(Launch launch) : this()
        {
            _launch = launch ?? new Launch();
            ImageCache.Synchronous = _launch.Probe || _launch.CapturePath != null; // sondes et captures photographient la page : rien n'y est différé (05/12)
            if (_mapView != null) _mapView.AnimateSky = !_launch.Probe; // en sonde, le ciel du globe ne bouge pas tout seul (lot 13)
            if (_launch.AnimateGlobe) StartGlobeDemo();
            Sounds.Muted = _launch.Isolated; // la sonde et les captures en silence (31/10 : l'essai sonore est terminé)
            // Sans projet à ouvrir (1.1.0) : le voile de l'accueil dès la première
            // image — l'application vide ne « flashe » plus avant l'écran d'accueil.
            if (!_launch.Isolated && _launch.PlotPath == null) ShowVeil();
            Opened += delegate { ScheduleUpdateCheck(); }; // la vérification silencieuse du lancement (01/10)
            Opened += delegate { _rightAnimationsOnAfterOpen = !_launch.Probe; }; // la colonne de droite glisse (1.0.3) — pas en sonde
            if (_launch.Isolated)
            {
                WindowState = WindowState.Normal;
                Width = 1400;
                Height = 860;
            }
            Opened += async delegate
            {
                await Task.Delay(50);
                if (_launch.PagesProbe != null)
                {
                    try { PagesDiagnostic(_launch.PagesProbe); }
                    catch (Exception error) { Console.WriteLine("PAGES ÉCHEC : " + error); Environment.ExitCode = 1; }
                    QuitNow();
                    return;
                }
                if (_launch.GraphProbe != null)
                {
                    try { GraphDiagnostic(_launch.GraphProbe); }
                    catch (Exception error) { Console.WriteLine("GRAPHE ÉCHEC : " + error); Environment.ExitCode = 1; }
                    QuitNow();
                    return;
                }
                if (_launch.EncyclopediaProbe != null)
                {
                    try { EncyclopediaDiagnostic(_launch.EncyclopediaProbe, _launch.EncyclopediaFolder); }
                    catch (Exception error) { Console.WriteLine("ENCYCLOPÉDIE ÉCHEC : " + error); Environment.ExitCode = 1; }
                    QuitNow();
                    return;
                }
                if (_launch.PlotPath != null)
                {
                    PendingOpen = null;
                    OpenFile(_launch.PlotPath);
                    if (_launch.SaveProbe)
                    {
                        // La sonde d'enregistrement (27/09) : le projet ouvert
                        // depuis un fichier, le vrai chemin de la fenêtre,
                        // verdict sur la sortie — pour attraper un
                        // « Object reference… » avec sa pile.
                        await Task.Delay(1500);
                        await SaveProbeSweep(null);
                    }
                }
                else if (_launch.SaveProbe)
                {
                    // Sans .plot : le parcours de l'accueil — projet neuf (ou
                    // le projet d'exemple avec --demo) enregistré sous un nom,
                    // un écrit créé, quelques mots tapés, puis le balayage.
                    await Task.Delay(500);
                    var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "marabook-sonde-save-" + Guid.NewGuid().ToString("N") + Persistence.PlotFile.Extension);
                    LoadProject(_launch.Demo ? SampleProject() : Project.CreateNew(), null);
                    _path = path;
                    AdoptFileName(_project, _path);
                    DoSave();
                    await SaveCompletion();
                    Console.WriteLine(LastSaveError == null ? "SAVE OK    projet neuf" : "SAVE ERROR projet neuf\n" + LastSaveError);
                    _binder.NewText(null);
                    await Task.Delay(600);
                    if (Composed != null && Composed.HasItem) Composed.TypeText("Sonde d'enregistrement.");
                    await Task.Delay(300);
                    await SaveProbeSweep(path);
                }
                else if (_launch.Demo || _launch.Probe)
                {
                    if (_welcome != null) _welcome.Close();
                    LoadProject(SampleProject(), null);
                    if (_launch.Demo && !_launch.Probe) { await Task.Delay(200); if (_launch.OpenTitle != null) OpenByTitle(_launch.OpenTitle); else SelectFirstText(); }
                    if (_launch.Demo && !_launch.Probe && _launch.SheetText && _sheetView != null) { await Task.Delay(100); _sheetView.ShowTextTabPublic(); }
                    if (_launch.Demo && !_launch.Probe && _launch.PlanChart && _planView != null) { await Task.Delay(100); _planView.ProbeShowChart(true); }
                    if (_launch.Demo && !_launch.Probe && _launch.Correction)
                    {
                        // Des relevés de chaque sorte dans l'écrit ouvert, pour voir le panneau garni (capture, 30/10).
                        BinderItem seeded = null;
                        foreach (var item in _project.AllItems()) if (item.Kind == ItemKind.Text && item.Title.StartsWith("Chapitre premier")) { seeded = item; break; }
                        if (seeded == null) foreach (var item in _project.AllItems()) if (item.Kind == ItemKind.Text && item.Document.Paragraphs.Count > 1) { seeded = item; break; }
                        if (seeded != null)
                        {
                            foreach (var text in new[] { "Le vent portait l'odeur des pins, et le vent portait aussi la pluie vers le village .",
                                "Un tezte avec une fôte, où Keira Varenh marchait vraiment lentement vers la citadelle ; y'a du vent, dit-il.",
                                "Le vent, encore le vent, et une gouverneuse qui attendait vraiment au bord du quai." })
                            {
                                var paragraph = new TextParagraph();
                                paragraph.Runs.Add(new TextRun { Text = text });
                                seeded.Document.Paragraphs.Add(paragraph);
                            }
                            _editor.Reload();
                        }
                        await Task.Delay(2200);
                        SetRightPanel(RightPanel.Correction);
                        await Task.Delay(600);
                    }
                    if (_launch.Demo && !_launch.Probe && _launch.PinTitle != null) { await Task.Delay(100); PinByTitle(_launch.PinTitle); }
                    if (_launch.Demo && !_launch.Probe && _launch.SelectTitle != null) { await Task.Delay(300); SelectTileByTitle(_launch.SelectTitle, _launch.Tint, _launch.TintAfter); }
                }
                if (_launch.Probe) { await Probes.Run(this); QuitNow(); return; }
                if (_launch.FontProbe != null) { FontProbe(_launch.FontProbe); QuitNow(); return; }
                if (_launch.WordProbe != null) { WordProbe(_launch.WordProbe); QuitNow(); return; }
                if (_launch.NamesProbe != null)
                {
                    try { NamesProbe(_launch.NamesProbe); }
                    catch (Exception error) { Console.WriteLine("NOMS ÉCHEC : " + error); Environment.ExitCode = 1; }
                    QuitNow();
                    return;
                }
                if (_launch.SpellingProbe != null)
                {
                    try { SpellingProbe(_launch.SpellingProbe); }
                    catch (Exception error) { Console.WriteLine("ORTHO ÉCHEC : " + error); Environment.ExitCode = 1; }
                    QuitNow();
                    return;
                }
                if (_launch.UpdateProbe) { UpdateProbe(); QuitNow(); return; }
                if (_launch.LocalUpdate != null)
                {
                    // Le banc d'essai de l'installation (29/12) : le dossier donné tient lieu de mise à jour déballée.
                    try
                    {
                        Updater.Install(new Updater.Prepared { Info = new Updater.Info { Version = "locale" }, Temp = System.IO.Path.GetDirectoryName(_launch.LocalUpdate.TrimEnd('\\', '/')), Content = _launch.LocalUpdate }, AppDomain.CurrentDomain.BaseDirectory);
                        Console.WriteLine("MAJ LOCALE lancée");
                    }
                    catch (Exception error) { Console.WriteLine("MAJ LOCALE ÉCHEC : " + error.Message); Environment.ExitCode = 1; }
                    QuitNow();
                    return;
                }
                if (_launch.UpdateRolledBack)
                    await MessageDialog.Show(this, "La mise à jour n'a pas pu démarrer : la version précédente a été remise en place.\n\nRéessayez plus tard depuis Aide › Vérifier les mises à jour, ou téléchargez la release depuis GitHub.",
                        "Mise à jour annulée", MessageButtons.OK, MessageIcon.Warning);
                // --open vaut aussi pour la capture d'un vrai .plot (1.0.6) : « Fiches »
                // ouvre la bibliothèque — le chrono MARABOOK_LIBRARY_TIMING=1 s'y mesure.
                if (_launch.CapturePath != null && !_launch.Demo && _launch.OpenTitle != null && _project != null)
                {
                    await Task.Delay(200); OpenByTitle(_launch.OpenTitle); await Task.Delay(200);
                    // « --open graphe » : la photo attend le calcul ; MARABOOK_GRAPH_ZOOM=3
                    // centre la carte, à ce zoom, sur la première fiche à portrait (28/10).
                    if (_graphView != null && _graphView.IsVisible)
                    {
                        await _graphView.LoadingForProbe;
                        await Task.Delay(300);
                        double zoom;
                        if (double.TryParse(Environment.GetEnvironmentVariable("MARABOOK_GRAPH_ZOOM"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out zoom))
                        {
                            _graphView.FocusPortraitForProbe(zoom);
                            await Task.Delay(300);
                        }
                    }
                }
                if (_launch.HelpImages != null) { await GenerateHelpImages(_launch.HelpImages); QuitNow(); return; }
                if (_launch.CapturePath != null) await CaptureAndQuit(_launch.CapturePath);
                else if (_launch.Lab) BuildLab().Show(this);
            };
        }

        // ------------------------------------------------------------ exposé aux sondes
        public Project Project { get { return _project; } }
        public BinderView Binder { get { return _binder; } }
        /// <summary>Sonde : l'Accueil.</summary>
        internal HomeView HomeForProbe { get { return _homeView; } }
        public BookView BookViewPublic { get { return _bookView; } }
        public CorkboardView Corkboard { get { return _corkboard; } }
        public SheetLibraryView SheetLibrary { get { return _sheetLibrary; } }
        /// <summary>La sélection multiple inspectée (1.0.3) : son compte, 0 sans lot.</summary>
        public int InspectedGroupCount { get { return _inspectedGroup == null ? 0 : _inspectedGroup.Count; } }
        public void BatchColorPublic(string hex) { if (_inspectedGroup != null) BatchColor(_inspectedGroup, hex); }
        public bool UndoPublic() { if (!_history.CanUndo) return false; _history.Undo(); return true; }
        public bool RedoPublic() { if (!_history.CanRedo) return false; _history.Redo(); return true; }
        internal int HistoryCountForProbe { get { return _history.Count; } }
        public double RightColumnWidth { get { return _inspectorCol.Width.Value; } }
        public void MarkDirtyPublic() { MarkDirty(); }
        public WelcomeWindow Welcome { get { return _welcome; } }
        /// <summary>Lancement isolé (sonde, capture, démo…) : pas de page du profil à l'accueil.</summary>
        public bool IsolatedLaunch { get { return _launch.Isolated; } }
        public string InspectorTitle { get { return _inspTitle == null ? "" : _inspTitle.Text ?? ""; } }
        public bool GraphToolsInInspectorForProbe { get { return _graphSection != null && _graphSection.IsVisible && _graphSection.Content != null; } }
        public bool InspectorAvailableForProbe { get { return IsPanelAvailable(RightPanel.Inspector); } }
        public string InspectorKind { get { return _inspKind == null ? "" : _inspKind.Text ?? ""; } }
        public string InspectorDetail { get { return _inspStats == null ? "" : _inspStats.Text ?? ""; } }
        public string StatusText { get { return _statusRight == null ? "" : _statusRight.Text ?? ""; } } // mots · signes EC (07/10)
        public string StatusRightText { get { return _statusRight == null ? "" : _statusRight.Text ?? ""; } }
        public string StatusPagesText { get { return _statusPages == null ? "" : _statusPages.Text ?? ""; } }
        public string StatusBookText { get { return _statusBook == null ? "" : _statusBook.Text ?? ""; } } // « Livre : N pages » (07/10)

        public void ShowJournalPublic() { ShowJournal(); }

        /// <summary>La vue du centre qui est visible (sondes) : editor, sheet,
        /// library, dictionary, home, plan, mindmap, corkboard, book, template,
        /// media, journal, ou « none ».</summary>
        public string VisibleView
        {
            get
            {
                if (_editor != null && _editor.IsVisible) return "editor";
                if (_sheetView != null && _sheetView.IsVisible) return "sheet";
                if (_sheetLibrary != null && _sheetLibrary.IsVisible) return "library";
                if (_dictionaryView != null && _dictionaryView.IsVisible) return "dictionary";
                if (_homeView != null && _homeView.IsVisible) return "home";
                if (_planView != null && _planView.IsVisible) return "plan";
                if (_timelineView != null && _timelineView.IsVisible) return "timeline";
                if (_timelineHub != null && _timelineHub.IsVisible) return "timelines";
                if (_astrolabeHub != null && _astrolabeHub.IsVisible) return "astrolabe";
                if (_mapView != null && _mapView.IsVisible) return "map";
                if (_mapsHub != null && _mapsHub.IsVisible) return "maps";
                if (_mindMapHost != null && _mindMapHost.IsVisible) return "mindmap";
                if (_corkboard != null && _corkboard.IsVisible) return "corkboard";
                if (_bookView != null && _bookView.IsVisible) return "book";
                if (_templateView != null && _templateView.IsVisible) return "template";
                if (_mediaView != null && _mediaView.IsVisible) return "media";
                if (_journalView != null && _journalView.IsVisible) return "journal";
                return "none";
            }
        }
        public void SetRightPanelPublic(RightPanel panel) { SetRightPanel(panel); }

        /// <summary>--open : l'élément de ce titre (ou « journal ») est ouvert
        /// avant la capture.</summary>
        /// <summary>« --maj-test » (01/10) : le chemin de la mise à jour tel que
        /// le lancement le suit — GitHub interrogé, la dernière release comparée
        /// à 0.0.0 (pour toujours la trouver plus récente), l'archive de ce
        /// système téléchargée et déballée dans un dossier temporaire, le
        /// contenu compté — puis tout est jeté. Rien n'est installé.</summary>
        private static void UpdateProbe()
        {
            Console.WriteLine("== Mise à jour (" + Updater.PortableZip + ")");
            var check = Updater.Run("0.0.0");
            Console.WriteLine("  GitHub : " + check.Message + (check.Latest == null ? "" : " — " + check.Latest.ZipUrl));
            if (!check.Available || check.Latest == null) { Console.WriteLine("  MAJ ÉCHEC : rien à télécharger"); Environment.ExitCode = 1; return; }
            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var prepared = Updater.Prepare(check.Latest);
                var files = System.IO.Directory.GetFiles(prepared.Content, "*", System.IO.SearchOption.AllDirectories).Length;
                Console.WriteLine("  téléchargée et déballée en " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s : " + files + " fichiers, "
                    + Updater.Exe + (System.IO.File.Exists(System.IO.Path.Combine(prepared.Content, Updater.Exe)) ? " présent" : " ABSENT")
                    + " (version " + prepared.Info.Version + ")");
                prepared.Discard();
                Console.WriteLine("  MAJ OK");
            }
            catch (Exception failure)
            {
                Console.WriteLine("  MAJ ÉCHEC : " + failure.Message);
                Environment.ExitCode = 1;
            }
            // La beta (13/10) : le verdict seul, rien n'est téléchargé — il
            // n'y en a pas forcément une, ce n'est pas un échec.
            var beta = Updater.RunBeta("0.0.0");
            Console.WriteLine("== Beta : " + beta.Message + (beta.Latest == null ? "" : " — " + (beta.Latest.ZipUrl.Length > 0 ? beta.Latest.ZipUrl : "sans asset pour ce système") + " (commit " + beta.Latest.Commit + ")"));
            Console.WriteLine("  build locale : " + (Updater.LocalCommit().Length > 0 ? Updater.LocalCommit() : "sans commit (hors CI)"));
        }

        /// <summary>« --police famille » (29/09) : comment le moteur résout la
        /// face pour chaque graisse — le nom réel, la graisse obtenue, les
        /// simulations (gras/oblique synthétiques). Diagnostic d'un corps
        /// rendu gras alors que la feuille dit maigre.</summary>
        private static void FontProbe(string family)
        {
            var engine = new AvaloniaFontEngine();
            Console.WriteLine("== Police « " + family + " »");
            foreach (var weight in new[] { 300, 400, 500, 600, 700 })
                foreach (var italic in new[] { false, true })
                {
                    var face = engine.Resolve(family, weight, italic);
                    Console.WriteLine("  demandé " + weight + (italic ? " italique" : "        ")
                        + " → " + (face.HasGlyphs ? face.File : "(sans glyphes)")
                        + "  graisse " + face.ActualWeight + (face.SimulatedBold ? "  GRAS SIMULÉ" : "") + (face.SimulatedItalic ? "  oblique simulé" : ""));
                }
            Console.WriteLine("  familles système contenant « " + family.Split(' ')[0] + " » :");
            foreach (var installed in Avalonia.Media.FontManager.Current.SystemFonts)
                if (installed.Name.IndexOf(family.Split(' ')[0], StringComparison.OrdinalIgnoreCase) >= 0)
                    Console.WriteLine("    " + installed.Name);
        }

        /// <summary>Diagnostic du dictionnaire (10/10) : « --mot a,b,c » — chaque
        /// mot accepté (avec ses radicaux) ou refusé (avec ses suggestions) par
        /// le moteur embarqué, dictionnaire complémentaire compris.</summary>
        private static void WordProbe(string words)
        {
            var engine = Correction.SpellDictionary.Default;
            if (engine == null) { Console.WriteLine("MOT — dictionnaire absent (dict/ à côté de l'exécutable)"); return; }
            Console.WriteLine("MOT — " + engine.StemCount + " radicaux");
            foreach (var raw in words.Split(','))
            {
                var word = raw.Trim();
                if (word.Length == 0) continue;
                bool noSuggest;
                var ok = engine.AcceptsDetail(word, out noSuggest);
                Console.WriteLine((ok ? "  accepté  " : "  REFUSÉ   ") + word
                    + (ok ? "   radicaux : " + string.Join(", ", engine.Stems(word).ToArray()) + (noSuggest ? "   (jamais proposé)" : "")
                          : "   suggestions : " + string.Join(", ", engine.Suggest(word).ToArray())));
            }
        }

        /// <summary>Diagnostic des fiches manquantes (12/10) : « --noms
        /// <fichier.plot> » — les noms propres récurrents de tous les écrits,
        /// avec le compte, le premier écrit, le contexte et les pastilles.</summary>
        private static void NamesProbe(string path)
        {
            var warnings = new List<string>();
            var project = Persistence.PlotFile.Load(path, warnings);
            var engine = Correction.SpellDictionary.Default;
            var names = Correction.MissingNames.Collect(project, null, delegate(string w) { return LexiconEntry.FindByForm(project.Lexicon, w) != null; },
                engine == null ? (Func<string, bool>)null : delegate(string w) { return engine.Accepts(w); });
            Console.WriteLine("NOMS — " + project.Name + " : " + names.Count + " candidat(s)");
            foreach (var name in names)
                Console.WriteLine("  " + name.Name + " ×" + name.Count + (name.HasSheet ? " [fiche]" : "") + (name.InLexicon ? " [dico]" : "")
                    + (engine != null && engine.Accepts(name.Name.ToLowerInvariant()) ? " [mot courant]" : "")
                    + "  — " + name.Where + " — " + name.Context.Replace("\n", " "));
        }

        /// <summary>Diagnostic de l'orthographe d'un projet (10/10) : « --ortho
        /// <fichier.plot> » — écrit par écrit (titres filtrés par
        /// MARABOOK_ORTHO_FIND, accents et casse pliés), les mots que le
        /// correcteur signalerait, avec leur compte ; le dictionnaire du
        /// projet est honoré, le dictionnaire global des réglages non.</summary>
        private static void SpellingProbe(string path)
        {
            var engine = Correction.SpellDictionary.Default;
            if (engine == null) { Console.WriteLine("ORTHO — dictionnaire absent"); return; }
            var warnings = new List<string>();
            var project = Persistence.PlotFile.Load(path, warnings);
            var filter = Correction.FrenchTokenizer.Fold((Environment.GetEnvironmentVariable("MARABOOK_ORTHO_FIND") ?? "").Trim());
            var checker = new Correction.SpellChecker(engine) { ProjectWords = project.Lexicon };
            Console.WriteLine("ORTHO — " + project.Name + " (" + warnings.Count + " avertissement(s), " + project.Lexicon.Count + " entrées au dictionnaire du projet)");
            var total = new Dictionary<string, int>();
            var neologisms = new Dictionary<string, string>();
            foreach (var item in project.AllItems())
            {
                if (item.Kind != ItemKind.Text || item.IsDescendantOf(project.Trash)) continue;
                if (filter.Length > 0 && !Correction.FrenchTokenizer.Fold(item.Title ?? "").Contains(filter)) continue;
                var counts = new Dictionary<string, int>();
                var context = Environment.GetEnvironmentVariable("MARABOOK_ORTHO_CONTEXT") == "1";
                foreach (var paragraph in item.Document.Paragraphs)
                    foreach (var finding in checker.CheckParagraph(paragraph, project.Styles))
                    {
                        // Un néologisme (1.0.5) a sa catégorie : listé à part, avec sa raison.
                        if (finding.Category == Correction.FindingCategory.Neologism) { neologisms[finding.Word] = finding.Message; continue; }
                        if (context)
                        {
                            // Le voisinage du mot, caractères non lettres en points de code (un tiret
                            // conditionnel, une espace fine, un trait d'union cachent un mot coupé).
                            var flat = PivotEdit.FlatText(paragraph);
                            var from = Math.Max(0, finding.Start - 24);
                            var to = Math.Min(flat.Length, finding.Start + finding.Length + 24);
                            var sb = new System.Text.StringBuilder();
                            for (var i = from; i < to; i++)
                            {
                                var c = flat[i];
                                if (char.IsLetterOrDigit(c) || c == ' ' || char.IsPunctuation(c) && c < 128) sb.Append(c);
                                else sb.Append("<U+" + ((int)c).ToString("X4") + ">");
                            }
                            Console.WriteLine("    " + finding.Word + " ← …" + sb + "…");
                        }
                        int n;
                        counts.TryGetValue(finding.Word, out n);
                        counts[finding.Word] = n + 1;
                        total.TryGetValue(finding.Word, out n);
                        total[finding.Word] = n + 1;
                    }
                var words = new List<string>(counts.Keys);
                words.Sort(string.CompareOrdinal);
                var parts = new List<string>();
                foreach (var word in words) parts.Add(word + (counts[word] > 1 ? " (" + counts[word] + ")" : ""));
                Console.WriteLine("— " + item.Title + " : " + counts.Count + " mot(s) inconnu(s)" + (parts.Count > 0 ? " : " + string.Join(", ", parts.ToArray()) : ""));
            }
            Console.WriteLine("TOTAL : " + total.Count + " mots inconnus distincts");
            if (neologisms.Count > 0)
            {
                Console.WriteLine("NÉOLOGISMES (" + neologisms.Count + ") :");
                foreach (var pair in neologisms) Console.WriteLine("  " + pair.Value);
            }
        }

        /// <summary>Diagnostic de la sélection (1.0.3) : la tuile de ce titre,
        /// colorée si demandé, choisie dans la vue affichée (tableau d'un
        /// livre ou d'un dossier, bibliothèque de fiches).</summary>
        private void SelectTileByTitle(string title, string tint, bool tintAfter)
        {
            if (_project == null) return;
            BinderItem target = null;
            foreach (var item in _project.AllItems())
                if (string.Equals(item.Title, title, StringComparison.OrdinalIgnoreCase)) { target = item; break; }
            if (target == null) return;
            if (!string.IsNullOrEmpty(tint) && !tintAfter)
            {
                target.CardColor = tint;
                RefreshOpenCorkboards();
                if (_sheetLibrary.IsVisible) _sheetLibrary.Refresh();
            }
            var ids = new[] { target.Id };
            if (_bookView.IsVisible) _bookView.TextsBoard.SelectForProbe(ids);
            else if (_corkboard.IsVisible) _corkboard.SelectForProbe(ids);
            else if (_sheetLibrary.IsVisible) _sheetLibrary.SelectForProbe(ids);
            // La carte CHOISIE puis recolorée : le tableau se rebâtit avec la
            // carte déjà sélectionnée (le cas du liseré perdu, 03/10).
            if (!string.IsNullOrEmpty(tint) && tintAfter)
            {
                target.CardColor = tint;
                RefreshOpenCorkboards();
                if (_sheetLibrary.IsVisible) _sheetLibrary.Refresh();
            }
        }

        /// <summary>Capture (hotfix 1.0.3-a) : épingle l'élément de ce titre sur le côté.</summary>
        public void PinByTitle(string title)
        {
            if (_project == null || string.IsNullOrEmpty(title)) return;
            foreach (var item in _project.AllItems())
                if (string.Equals(item.Title, title, StringComparison.OrdinalIgnoreCase)) { PinToSide(item); return; }
        }

        public void OpenByTitle(string title)
        {
            if (_project == null || string.IsNullOrEmpty(title)) return;
            if (title == "journal") { ShowJournal(); return; }
            if (title == "graphe") { ShowGraph(); return; } // la carte des liens (28/10)
            foreach (var item in _project.AllItems())
                if (string.Equals(item.Title, title, StringComparison.OrdinalIgnoreCase)) { _binder.SelectItem(item.Id, true); return; }
            foreach (var root in _project.Roots)
                if (string.Equals(root.Title, title, StringComparison.OrdinalIgnoreCase)) { _binder.SelectItem(root.Id, true); return; }
        }

        /// <summary>La sonde d'enregistrement (27/09) : enregistrer (manuel
        /// puis automatique) sur le projet tel quel, puis un élément de chaque
        /// nature ouvert au centre (le rinçage des vues change avec la vue
        /// ouverte) et l'enregistrement après chacun ; verdict par ligne sur la
        /// sortie, la pile complète après un échec. Quitte à la fin, efface le
        /// fichier temporaire s'il y en a un.</summary>
        private async Task SaveProbeSweep(string temporaryPath)
        {
            DoSave();
            await SaveCompletion();
            Console.WriteLine(LastSaveError == null ? "SAVE OK    manuel" : "SAVE ERROR manuel\n" + LastSaveError);
            MarkDirty();
            Autosave();
            await SaveCompletion();
            Console.WriteLine(LastSaveError == null ? "SAVE OK    automatique" : "SAVE ERROR automatique\n" + LastSaveError);
            var seen = new HashSet<ItemKind>();
            foreach (var item in new List<BinderItem>(_project.AllItems()))
            {
                if (!seen.Add(item.Kind)) continue;
                _binder.SelectItem(item.Id, true);
                await Task.Delay(700);
                MarkDirty();
                SaveProject(true);
                await SaveCompletion();
                Console.WriteLine((LastSaveError == null ? "SAVE OK    " : "SAVE ERROR ") + item.Kind + " « " + item.Title + " » (" + VisibleView + ")" + (LastSaveError == null ? "" : "\n" + LastSaveError));
            }
            foreach (RightPanel panel in Enum.GetValues(typeof(RightPanel)))
            {
                SetRightPanelPublic(panel);
                await Task.Delay(300);
                MarkDirty();
                SaveProject(true);
                await SaveCompletion();
                Console.WriteLine((LastSaveError == null ? "SAVE OK    " : "SAVE ERROR ") + "panneau " + panel + (LastSaveError == null ? "" : "\n" + LastSaveError));
            }
            if (temporaryPath != null) { try { System.IO.File.Delete(temporaryPath); } catch { } }
            QuitNow();
        }

        /// <summary>Quitter sans question (sondes, captures) : rien à enregistrer.</summary>
        /// <summary>--pages <fichier.plot> (09/10) : pour chaque livre du
        /// projet, texte par texte, le compte de pages SEUL (celui du cache
        /// de la coquille : panneau Publication, folios, barre d'état) contre
        /// la place du texte dans le PDF publié (une seule composition du
        /// manuscrit compilé). Le désaccord de Rémi sur « Le serment des
        /// gardiens du feu » : 518 pages au panneau, 325 au BAT.</summary>
        private void PagesDiagnostic(string path)
        {
            var warnings = new List<string>();
            var project = Persistence.PlotFile.Load(path, warnings);
            var fonts = new AvaloniaFontEngine();
            Console.WriteLine("PAGES — " + project.Name + " (" + warnings.Count + " avertissement(s) au chargement, format v" + project.LoadedFormatVersion + ")");
            foreach (var book in project.AllItems())
            {
                if (book.Kind != ItemKind.Book || book.Book == null) continue;
                var texts = new List<BinderItem>();
                CollectBookTexts(book, texts);
                var setup = book.Book.Template;
                var bookStyles = project.Styles.EffectiveFor(book);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var compiled = Links.Strip(Exchange.Compiler.Build(project, book, new Exchange.CompileOptions
                {
                    TitlePage = false, ChapterHeadings = false, PageBreakPerText = true, RectoChapterStarts = true
                }));
                var merged = Print.Composer.Compose(compiled, bookStyles, setup, project, fonts);
                var mergedMs = watch.ElapsedMilliseconds;
                var starts = new List<int>();
                var cursor = 0;
                foreach (var text in texts) { starts.Add(cursor); cursor += text.Document.Paragraphs.Count; }
                Func<int, int> pageOf = delegate(int paragraph)
                {
                    for (var p = 0; p < merged.Pages.Count; p++)
                        foreach (var line in merged.Pages[p].Lines)
                            if (line.ParagraphIndex >= paragraph) return p;
                    return merged.Pages.Count;
                };
                Console.WriteLine("Livre « " + book.Title + " » : " + texts.Count + " textes, format " + setup.PageWidthMm + "×" + setup.PageHeightMm
                    + " mm, marges " + setup.MarginTopMm + "/" + setup.MarginBottomMm + "/" + setup.MarginLeftMm + "/" + setup.MarginRightMm);
                Console.WriteLine("  PDF publié : " + merged.Pages.Count + " pages, " + compiled.Paragraphs.Count + " paragraphes, " + mergedMs + " ms");
                Console.WriteLine("  " + "texte".PadRight(34) + " cache  page-propre  début-cache  début-PDF  pages-PDF (verso blanc compris)");
                var offset = 0; var panel = 0;
                for (var i = 0; i < texts.Count; i++)
                {
                    var text = texts[i];
                    var own = text.Page ?? project.Page;
                    var alone = Print.Composer.Compose(Links.Strip(text.Document), project.Styles.EffectiveFor(text), BookInfo.CountingPageFor(text, project), project, fonts);
                    var a = alone.Pages.Count;
                    var cuts = 0; var loose = 0;
                    foreach (var layout in alone.Paragraphs) if (layout != null) foreach (var line in layout.Lines) { if (line.Hyphenated) cuts++; if (line.Loose) loose++; }
                    var find = Environment.GetEnvironmentVariable("MARABOOK_PAGES_FIND");
                    if (!string.IsNullOrEmpty(find) && alone.Source != null)
                        for (var q = 0; q < alone.Source.Paragraphs.Count && q < alone.Paragraphs.Count; q++)
                        {
                            if (alone.Paragraphs[q] == null || alone.Source.Paragraphs[q].ToPlainText().IndexOf(find, StringComparison.Ordinal) < 0) continue;
                            Console.WriteLine("  — « " + text.Title + " », paragraphe " + q + " (" + alone.Paragraphs[q].Lines.Count + " lignes) :");
                            foreach (var line in alone.Paragraphs[q].Lines)
                            {
                                var sb = new System.Text.StringBuilder();
                                foreach (var piece in line.Pieces) sb.Append(piece.Text ?? " ");
                                Console.WriteLine("      |" + sb + "|" + (line.Hyphenated ? "  (coupe)" : "") + (line.Loose ? "  (LÂCHE ×" + line.LooseRatio.ToString("0.00") + ")" : ""));
                            }
                        }
                    var b = Print.Composer.Compose(Links.Strip(text.Document), project.Styles.EffectiveFor(text), own, project, fonts).Pages.Count;
                    var startPdf = pageOf(starts[i]);
                    var endPdf = i + 1 < texts.Count ? pageOf(starts[i + 1]) : merged.Pages.Count;
                    if (panel % 2 == 1) panel++;
                    var startPanel = panel;
                    panel += a;
                    var title = (text.Title ?? "").Length > 34 ? text.Title.Substring(0, 34) : (text.Title ?? "").PadRight(34);
                    Console.WriteLine("  " + title + " " + a.ToString().PadLeft(5) + " " + b.ToString().PadLeft(10) + " " + (startPanel + 1).ToString().PadLeft(12)
                        + " " + (startPdf + 1).ToString().PadLeft(10) + " " + (endPdf - startPdf).ToString().PadLeft(10)
                        + (startPanel != startPdf ? "   ≠ DÉBUT" : "") + (!own.SameLayout(setup) ? "   format ≠ livre" : "") + "   (" + cuts + " coupes, " + loose + " lâches)");
                    offset = panel;
                }
                Console.WriteLine("  Total panneau Publication (comptes seuls + rectos) : " + panel + "   |   PDF : " + merged.Pages.Count);
            }
        }

        public void QuitNow()
        {
            _dirty = false;
            _closeConfirmed = true;
            Close();
        }
        public EditorView Editor { get { return _editor; } }
        public SheetView Sheet { get { return _sheetView; } }
        internal SheetLibraryView SheetLibraryForProbe { get { return _sheetLibrary; } }
        internal LexiconPanel LexiconPanelForProbe { get { return _lexiconPanel; } }
        internal History.HistoryManager HistoryForProbe { get { return _history; } }
        internal PinnedPanel PinnedPanelForProbe { get { return _pinnedPanel; } }
        internal PlanView PlanForProbe { get { return _planView; } }
        public ComposedView Composed { get { return _editor == null ? null : _editor.Composed; } }

        /// <summary>La fenêtre des Préférences ouverte, ou null.</summary>
        private static PreferencesDialog OpenPreferencesWindow()
        {
            var desktop = Avalonia.Application.Current == null ? null
                : Avalonia.Application.Current.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
            if (desktop == null) return null;
            foreach (var window in desktop.Windows)
                if (window is PreferencesDialog) return (PreferencesDialog)window;
            return null;
        }

        /// <summary>La sonde ferme le projet : l'accueil revient par-dessus.</summary>
        public void CloseProjectPublic()
        {
            CommitActive();
            ShowWelcome();
        }

        /// <summary>La démo ouvre le premier écrit non vide du projet (la
        /// capture montre l'éditeur, pas l'invite).</summary>
        public void SelectFirstText()
        {
            if (_project == null) return;
            var first = FirstText(_project.Roots);
            if (first != null) _binder.SelectItem(first.Id, true);
        }

private static BinderItem FirstText(IEnumerable<BinderItem> items)
        {
            foreach (var item in items)
            {
                if (item.Kind == ItemKind.Text && item.Document != null && item.Document.ToPlainText().Trim().Length > 0) return item;
                var inner = FirstText(item.Children);
                if (inner != null) return inner;
            }
            return null;
        }

public static Project SampleProject()
        {
            var project = Project.CreateNew();
            var writings = project.Category(Project.KeyWritings);
            var book = new BinderItem { Title = "Le marabout et la mer", Kind = ItemKind.Book, Parent = writings };
            writings.Children.Add(book);
            var chapters = new[]
            {
                "Chapitre premier — Le vent des pins",
                "Chapitre deux — La maison aux volets",
                "Chapitre trois — L'odeur de la marée"
            };
            foreach (var title in chapters)
            {
                var text = new BinderItem { Title = title, Kind = ItemKind.Text, Parent = book };
                text.Document = TextDocument.FromPlainText(
                    "Le vent portait l'odeur des pins jusqu'au village, et personne ne songeait encore à fermer les volets.\n\n" +
                    "La mer, au loin, avait la couleur d'une ardoise mouillée.");
                book.Children.Add(text);
            }
            // Une couverture (30/09) : la tuile du livre devient le livre vu de face.
            // À côté de l'exe (publié), sinon à la racine du dépôt (Debug).
            foreach (var coverPath in new[] {
                System.IO.Path.Combine(AppContext.BaseDirectory, "assets", "marabook.png"),
                System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "assets", "marabook.png") })
                if (System.IO.File.Exists(coverPath)) { book.ImageId = project.AddImage(System.IO.File.ReadAllBytes(coverPath), ".png"); break; }
            var research = project.Category(Project.KeyResearch);
            research.Children.Add(new BinderItem { Title = "Carte du littoral", Kind = ItemKind.Media, Parent = research });
            research.Children.Add(new BinderItem { Title = "Notes sur les marées", Kind = ItemKind.Text, Parent = research });
            var sheets = project.Category(Project.KeySheets);
            var folder = new BinderItem { Title = "Personnages", Kind = ItemKind.Folder, Parent = sheets };
            sheets.Children.Add(folder);
            var keira = new BinderItem { Title = "Keira Varenh", Kind = ItemKind.Sheet, Parent = folder, CardColor = "#C0392B" };
            var marabout = new BinderItem { Title = "Le marabout", Kind = ItemKind.Sheet, Parent = folder };
            // Keira est un Personnage (1.0.4) : la catégorie, le modèle livré,
            // « En un mot » rempli (l'accroche de sa carte) et un champ de
            // Narration — les captures et sondes voient une fiche à modèle.
            var characters = project.SheetCategories.Count > 0 ? project.SheetCategories[0] : null;
            var characterTemplate = characters == null ? null : project.FindTemplate(characters.TemplateId);
            if (characters != null && characterTemplate != null)
            {
                keira.CategoryId = characters.Id;
                keira.TemplateId = characterTemplate.Id;
                string narration = "";
                foreach (var field in characterTemplate.Fields)
                {
                    if (field.Name == "En un mot") keira.FieldValues[field.Id] = "Têtue, loyale, incapable de mentir";
                    if (field.Name == "Rôle") { keira.FieldValues[field.Id] = "Protagoniste"; narration = field.Group; }
                    if (field.Name == "Objectif") keira.FieldValues[field.Id] = "Ramener le marabout au rivage avant la marée";
                }
                // Un champ LISTE dans le modèle du projet d'exemple seulement
                // (07/10) : les captures montrent les pastilles à croix et la
                // liste à puces du wiki, avec un élément qui porte un lien.
                var talents = new SheetField { Name = "Talents", Kind = FieldKinds.List, Group = narration };
                characterTemplate.Fields.Add(talents);
                keira.FieldValues[talents.Id] = "escrime, lecture des marées, [[Le marabout|élève du marabout]]";
            }
            // Un corps Markdown (1.0.4) : un lien wiki, un nom inventé (le
            // correcteur le souligne — c'est voulu, la capture le montre).
            keira.Document = TextDocument.FromPlainText(
                "Née à Ourkhal, sur le littoral, Keira a grandi parmi les pêcheurs.\n\n"
                + "Son mentor, [[Le marabout]], lui a appris à lire les marées — et à se taire quand elles montent.");
            folder.Children.Add(keira);
            folder.Children.Add(marabout);
            // Une relation (29/09) : le wiki montre un lien vers une fiche (captures, sondes).
            keira.Relations.Add(new SheetRelation { Kind = "mentor", TargetId = marabout.Id });
            var plans = project.Category(Project.KeyPlans);
            // Un plan garni (30/09) : la vue Intensité a de quoi tracer.
            var plan = new BinderItem { Title = "Plan en trois actes", Kind = ItemKind.Plan, Parent = plans, Plan = new PlanInfo() };
            AddPlanColumn(plan, "Acte I — L'appel", "Le vent se lève|1", "La lettre du marabout|2");
            AddPlanColumn(plan, "Acte II — La maison aux volets clos", "Le naufrage|4", "Une nuit sans lune|3");
            AddPlanColumn(plan, "Acte III — La grande marée", "Le retour du marabout|5");
            AddPlanColumn(plan, "Épilogue", "La mer, au loin|2");
            plans.Children.Add(plan);
            // Les frises d'exemple (1.2.0) : un calendrier inventé à trois ères, sa chronique, et une frise sur le calendrier de notre monde.
            TimelineSamples.Seed(project);
            // Une carte mentale garnie (26/10) quand le module Mental-O est là
            // (MARABOOK_DLC_ROOT pour une capture ou une sonde avec le DLC).
            var mindMaps = MindMapModules.Provider;
            if (mindMaps != null)
            {
                var maps = project.Category(Project.KeyMindMaps);
                if (maps != null)
                {
                    try { maps.Children.Add(new BinderItem { Title = "Carte de démo", Kind = ItemKind.MindMap, Parent = maps, MapBytes = mindMaps.SampleMap("Carte de démo") }); }
                    catch { }
                }
            }
            return project;
        }

        private static void AddPlanColumn(BinderItem plan, string title, params string[] entries)
        {
            var column = new PlanColumn { Title = title };
            foreach (var entry in entries)
            {
                var bar = entry.LastIndexOf('|');
                column.Entries.Add(new PlanEntry { Text = entry.Substring(0, bar), Intensity = int.Parse(entry.Substring(bar + 1)) });
            }
            plan.Plan.Columns.Add(column);
        }

        // ------------------------------------------------------------ captures et laboratoire

private Window BuildLab()
        {
            var panel = new StackPanel { Margin = new Thickness(20), Spacing = 10 };
            panel.Children.Add(new TextBlock { Text = "1. TextBlock nu : Boutons, sélections, liens" });
            panel.Children.Add(new ScrollViewer { Content = new TextBlock { Text = "2. Dans un ScrollViewer : Boutons, sélections, liens" }, Height = 30 });
            var tabs = new TabControl();
            tabs.Items.Add(new TabItem { Header = "Onglet", Content = new TextBlock { Text = "3. Dans un TabControl : Boutons, sélections, liens" } });
            panel.Children.Add(tabs);
            panel.Children.Add(new CheckBox { Content = "4. Libellé de case : Boutons, sélections, liens" });
            var choices = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
            choices.Children.Add(new CheckBox { Content = "4b. Case cochée", IsChecked = true });
            choices.Children.Add(new RadioButton { Content = "Radio choisie", GroupName = "lab", IsChecked = true });
            choices.Children.Add(new RadioButton { Content = "Radio au repos", GroupName = "lab" });
            panel.Children.Add(choices);
            panel.Children.Add(new TextBlock { Text = "5. TextBlock Wrap : Boutons, sélections, liens", TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text = "6. TextBlock FontSize 12 SoftText : Boutons, sélections, liens", FontSize = 12, Foreground = Chrome.SoftText });
            var stackInGrid = new Grid();
            stackInGrid.Children.Add(new TextBlock { Text = "7. Dans un Grid : Boutons, sélections, liens" });
            panel.Children.Add(stackInGrid);
            var dock = new DockPanel();
            dock.Children.Add(new TextBlock { Text = "8. Dans un DockPanel : Boutons, sélections, liens" });
            panel.Children.Add(dock);
            return new Window { Title = "Lab", Width = 700, Height = 420, Background = Chrome.RaisedBg, Content = panel };
        }

private async Task CaptureAndQuit(string path)
        {
            if (_launch.Prefs)
            {
                OpenPreferences();
                await Task.Delay(300);
                var preferences = OpenPreferencesWindow();
                if (_launch.PrefsTab >= 0 && preferences != null && _launch.PrefsTab < preferences.Tabs.Items.Count)
                {
                    preferences.Tabs.SelectedIndex = _launch.PrefsTab;
                    await Task.Delay(400);
                }
            }
            Window lab = null;
            if (_launch.Lab) { lab = BuildLab(); lab.Show(this); await Task.Delay(300); }
            await Task.Delay(500);
            await Dispatcher.UIThread.InvokeAsync(delegate { }, DispatcherPriority.Render);
            try
            {
                Control content = lab != null ? (Control)lab.Content
                    : OpenPreferencesWindow() != null ? (Control)OpenPreferencesWindow().Content
                    : _welcome != null ? (Control)_welcome.Content : (Control)Content;
                var scale = _launch.Scale > 0 ? _launch.Scale : 1;
                var size = new PixelSize(Math.Max(1, (int)(content.Bounds.Width * scale)), Math.Max(1, (int)(content.Bounds.Height * scale)));
                using (var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale)))
                {
                    // MARABOOK_LIBRARY_TIMING=1 (1.0.6) : le coût d'UNE image entière, rendue dix fois.
                    if (Environment.GetEnvironmentVariable("MARABOOK_LIBRARY_TIMING") == "1")
                    {
                        bitmap.Render(content);
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        for (var i = 0; i < 10; i++) bitmap.Render(content);
                        Console.WriteLine("[rendu] 10 images en " + watch.ElapsedMilliseconds + " ms (" + (watch.ElapsedMilliseconds / 10.0).ToString("0.0") + " ms l'image)");
                    }
                    bitmap.Render(content);
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)));
                    // LE FOND DE LA FENÊTRE (24/12) : la capture rend le CONTENU ; le fond, lui, est peint par la fenêtre
                    // — là où le contenu ne peint rien (un skin dont une zone laisse voir la fenêtre), l'image sortait
                    // transparente. Le contenu est donc posé sur le fond de sa fenêtre, comme à l'écran.
                    var owner = TopLevel.GetTopLevel(content) as Window ?? this;
                    var ground = owner.Background as ISolidColorBrush;
                    if (ground == null || ground.Color.A < 255) ground = Chrome.WindowBg as ISolidColorBrush ?? Brushes.White;
                    using (var flat = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale)))
                    {
                        using (var context = flat.CreateDrawingContext())
                        {
                            var area = new Rect(0, 0, size.Width / scale, size.Height / scale);
                            context.FillRectangle(ground, area);
                            context.DrawImage(bitmap, area);
                        }
                        flat.Save(path);
                    }
                }
                Console.WriteLine("capture : " + path + " (" + size.Width + "×" + size.Height + ")");
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("capture impossible : " + error);
            }
            QuitNow();
        }
    }
}
