using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Threading;
using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    // LES FRISES dans la fenêtre (1.2.0, 12/11/2026) : la page de la racine
    // « Frises », l'écran d'une frise, son panneau dans le Général du rail,
    // les systèmes temporels, et le lien vers la temporalité (Ctrl+!).
    public partial class MainWindow
    {
        private TimelineView _timelineView;       // une frise
        private TimelineHubView _timelineHub;     // la racine « Chronologie » (les frises)
        private ContentControl _timelineSection;  // le panneau de la frise dans le Général

        private void BuildTimelineViews(Panel center)
        {
            _timelineView = new TimelineView { IsVisible = false };
            _timelineView.Edited += delegate
            {
                MarkDirty();
                UpdateStats();
                if (_sheetLibrary.IsVisible) _sheetLibrary.RefreshEpoch();
            };
            _timelineView.NavigateRequested += delegate(BinderItem item) { _binder.SelectItem(item.Id); };
            _timelineView.PlaceRequested += OpenEventPlace;
            _timelineView.RenameRequested += delegate
            {
                if (_current == null || _current.Kind != ItemKind.Timeline) return;
                _binder.RenameQuiet(_current);
                _timelineView.Refresh();
                UpdateInspector();
            };
            _timelineView.BackRequested += delegate
            {
                var root = _project == null ? null : _project.Category(Project.KeyTimelines);
                if (root != null) _binder.SelectItem(root.Id);
            };
            _timelineView.SystemEditRequested += delegate(TimeSystem system) { EditTimeSystem(system); };
            _timelineView.InspectorChanged += delegate { UpdateStats(); };
            _timelineView.CalculatorRequested += ShowCalculator;
            center.Children.Add(_timelineView);
            AttachTimelineZoom();

            _timelineHub = new TimelineHubView(true) { IsVisible = false }; // la page « Chronologie » : les frises (16/11)
            _timelineHub.OtherPageRequested += delegate { SelectRoot(Project.KeyAstrolabe); };
            _timelineHub.ParallelRequested += delegate { AskParallel(); };
            _timelineHub.OpenRequested += delegate(BinderItem item) { _binder.SelectItem(item.Id); };
            _timelineHub.NewTimelineRequested += delegate { _binder.NewTimeline(null); };
            _timelineHub.NewSystemRequested += delegate { EditTimeSystem(null); };
            _timelineHub.OurSystemRequested += delegate { AddOurSystem(); };
            _timelineHub.EditSystemRequested += delegate(TimeSystem system) { EditTimeSystem(system); };
            _timelineHub.RemoveSystemRequested += delegate(TimeSystem system) { RemoveTimeSystem(system); };
            _timelineHub.CalculatorRequested += delegate(TimeSystem system) { ShowCalculator(system, null); };
            _timelineHub.EditWorldRequested += delegate(World world) { EditWorld(world); };
            _timelineHub.RemoveWorldRequested += delegate(World world) { RemoveWorld(world); };
            center.Children.Add(_timelineHub);
        }

        internal TimelineView TimelineForProbe { get { return _timelineView; } }
        internal TimelineHubView TimelineHubForProbe { get { return _timelineHub; } }
        internal void FollowLinkForProbe(string target) { NavigateToTitle(target); }
        internal void ToggleEpochForProbe(bool configure) { ToggleEpoch(configure); }
        internal string InspectorKindForProbe { get { return _inspKind == null ? "" : _inspKind.Text ?? ""; } }

        /// <summary>Le panneau de la frise ouverte dans le Général du rail : le
        /// nombre d'événements, la durée totale de la temporalité, celle de
        /// l'ère — et la brique choisie.</summary>
        private void RefreshTimelineSection(BinderItem item)
        {
            if (_timelineSection == null || _timelineView == null) return;
            var shown = item != null && item.Kind == ItemKind.Timeline && _timelineView.IsVisible && _timelineView.ShowsItem(item);
            var content = shown ? _timelineView.Inspector : null;
            if (!ReferenceEquals(_timelineSection.Content, content)) _timelineSection.Content = content;
            _timelineSection.IsVisible = shown;
        }

        /// <summary>« Temporalité par segments » : crée (system null) ou modifie
        /// un système temporel. Les briques gardent leur place sur l'axe ; les
        /// liens de date, eux, sont du texte — on prévient s'ils existent.</summary>
        private async void EditTimeSystem(TimeSystem system)
        {
            if (_project == null) return;
            var creating = system == null || !_project.TimeSystems.Contains(system);
            var edited = await TimeSystemDialog.Edit(this, _project, system ?? TimeSystemDialog.Template(_project), creating);
            if (edited == null) return;
            // Lot 2 : chaque date des frises de ce système est RELUE dans le nouveau
            // (une brique « E2.905 » reste « E2.905 » si l'ère 1 s'allonge) ; ce qui ne
            // s'y lit plus passe en attente (Problèmes, au rail) ; les liens de date
            // dont l'écriture change sont réécrits. Le tout s'annule d'un Ctrl+Z.
            var change = TimeSystemChange.Build(_project, creating ? null : system, edited);
            _history.Run(new History.TimeSystemEditAction(_project, change, creating));
            if (!change.TouchesDates) return;
            var parts = new List<string>();
            if (change.Moved > 0) parts.Add(TimeSystem.Count(change.Moved, "événement replacé", "événements replacés"));
            if (change.Pending > 0) parts.Add(TimeSystem.Count(change.Pending, "événement en attente", "événements en attente") + " (Problèmes, au rail)");
            if (change.LinksRewritten > 0) parts.Add(TimeSystem.Count(change.LinksRewritten, "lien de date réécrit", "liens de date réécrits"));
            if (change.LinksUnreadable > 0) parts.Add(TimeSystem.Count(change.LinksUnreadable, "lien de date devenu illisible", "liens de date devenus illisibles"));
            if (parts.Count == 0) parts.Add("L'époque suit la nouvelle notation");
            ShowToast(null, "Temporalité modifiée", string.Join(" · ", parts.ToArray()) + ".", Ui.ActionKeys("undo") + " annule le changement", 7);
        }

        /// <summary>Un monde de l'Astrolabe (14/11) : créé (world null) ou modifié —
        /// sa taille, ses saisons, ses lunes, et les calendriers qui y vivent.
        /// Ctrl+Z rend les mondes d'avant.</summary>
        private async void EditWorld(World world)
        {
            if (_project == null) return;
            var creating = world == null || !_project.Worlds.Contains(world);
            if (creating) world = NewWorldDraft();
            var choice = await WorldDialog.Edit(this, _project, world, creating);
            if (choice == null) return;
            ApplyWorld(creating ? null : world, choice);
        }

        /// <summary>Le brouillon d'un monde : nommé, et prérempli des données du
        /// NÔTRE (15/11, Rémi) — taille, inclinaison, année, saisons, Soleil, Lune :
        /// des valeurs qu'on sait mesurer, à garder ou à changer.</summary>
        private World NewWorldDraft()
        {
            var draft = World.Earth();
            draft.Name = "Nouveau monde";
            // SAUF la durée réelle de l'année (16/11) : 365,2422 jours posés sur un calendrier de
            // 360 font glisser les saisons de cinq jours par an sans que l'auteur l'ait voulu (le
            // projet « TEST SGF » de Rémi). Vide, l'année réelle est celle du calendrier : aucun glissement.
            draft.SolarYear = 0;
            var number = 2;
            while (_project.Worlds.Exists(delegate(World w) { return w.Name == draft.Name; })) draft.Name = "Nouveau monde " + number++;
            return draft;
        }

        private void ApplyWorld(World replaced, WorldChoice choice)
        {
            var before = History.WorldsEditAction.Snapshot(_project);
            var links = History.WorldsEditAction.Links(_project);
            var index = replaced == null ? -1 : _project.Worlds.IndexOf(replaced);
            if (index >= 0) _project.Worlds[index] = choice.World;
            else _project.Worlds.Add(choice.World);
            foreach (var system in _project.TimeSystems)
            {
                if (choice.SystemIds.Contains(system.Id)) system.WorldId = choice.World.Id;
                else if (system.WorldId == choice.World.Id) system.WorldId = null;
            }
            _history.Push(new History.WorldsEditAction(_project, before, links));
            MarkDirty();
            RefreshTimelineViews();
        }

        private async void RemoveWorld(World world)
        {
            if (_project == null || world == null) return;
            var answer = await MessageDialog.Show(this, "Retirer le monde « " + world.Name + " » du projet ?\n\nSes saisons et ses lunes ne s'afficheront plus dans les calendriers qui y vivaient.", "Astrolabe",
                MessageButtons.YesNo, MessageIcon.Question);
            if (answer != MessageResult.Yes) return;
            var before = History.WorldsEditAction.Snapshot(_project);
            var links = History.WorldsEditAction.Links(_project);
            _project.Worlds.Remove(world);
            foreach (var system in _project.TimeSystems) if (system.WorldId == world.Id) system.WorldId = null;
            _history.Push(new History.WorldsEditAction(_project, before, links));
            MarkDirty();
            RefreshTimelineViews();
        }

        /// <summary>Le calendrier de notre monde, ajouté tel quel au projet (16/11 : l'étape 1 de l'Astrolabe en un clic). Ctrl+Z le retire.</summary>
        private void AddOurSystem()
        {
            if (_project == null || _project.TimeSystems.Exists(delegate(TimeSystem s) { return s.Name == TimeSystem.GregorianName; })) return;
            var change = TimeSystemChange.Build(_project, null, TimeSystem.Gregorian());
            _history.Run(new History.TimeSystemEditAction(_project, change, true));
            RefreshTimelineViews();
        }

        internal void ApplyWorldForProbe(World replaced, WorldChoice choice) { ApplyWorld(replaced, choice); }
        internal World NewWorldDraftForProbe() { return NewWorldDraft(); }

        private async void RemoveTimeSystem(TimeSystem system)
        {
            if (_project == null || system == null || Timelines.UsesOf(_project, system) > 0) return;
            var answer = await MessageDialog.Show(this, "Retirer le système « " + system.Name + " » du projet ?", "Systèmes temporels",
                MessageButtons.YesNo, MessageIcon.Question);
            if (answer != MessageResult.Yes) return;
            _project.TimeSystems.Remove(system);
            foreach (var world in _project.Worlds) if (world.ReferenceSystemId == system.Id) world.ReferenceSystemId = null; // sa référence partie : le premier calendrier du monde
            MarkDirty();
            RefreshTimelineViews();
        }

        /// <summary>Tout ce qui montre une frise ou une date se relit.</summary>
        private void RefreshTimelineViews()
        {
            if (_timelineView != null && _timelineView.IsVisible) _timelineView.Refresh();
            if (_timelineHub != null && _timelineHub.IsVisible) _timelineHub.Refresh();
            if (_astrolabeHub != null && _astrolabeHub.IsVisible) _astrolabeHub.Refresh();
            if (_mapView != null && _mapView.IsVisible) _mapView.Refresh(); // le monde d'une carte a pu changer
            if (_sheetLibrary != null && _sheetLibrary.IsVisible) _sheetLibrary.RefreshEpoch();
            if (_sheetView != null && _sheetView.IsVisible) _sheetView.RefreshEpoch();
            if (_calculatorPanel != null && HasCalculatorPanel) _calculatorPanel.Reload(); // ses systèmes ont pu changer
            UpdateInspector();
            UpdateStats();
        }

        /// <summary>Un rétrolien cliqué (20/11) : ce qui cite la fiche s'ouvre
        /// à l'endroit précis — l'événement choisi dans sa frise, le repère
        /// ou la zone sur sa carte, l'arbre de la fiche parente.</summary>
        internal void OpenBacklink(Backlink link)
        {
            if (link == null || link.Item == null || _project == null || _project.FindById(link.Item.Id) == null) return;
            _binder.SelectItem(link.Item.Id);
            if (link.Group == Backlink.Events && link.RefId != null)
                Ui.Post(Avalonia.Threading.DispatcherPriority.Background, delegate { if (ReferenceEquals(_current, link.Item)) _timelineView.SelectEvent(link.RefId); });
            else if (link.Group == Backlink.Maps && link.RefId != null && link.Item.Map != null)
                Ui.Post(Avalonia.Threading.DispatcherPriority.Background, delegate
                {
                    if (!ReferenceEquals(_current, link.Item)) return;
                    MapZone zone = null;
                    MapMarker marker = null;
                    foreach (var candidate in link.Item.Map.Markers) if (candidate.Id == link.RefId) marker = candidate;
                    foreach (var candidate in link.Item.Map.Zones) if (candidate.Id == link.RefId) zone = candidate;
                    if (zone != null || marker != null) _mapView.Select(zone, marker);
                });
            else if (link.Group == Backlink.Trees)
                Ui.Post(Avalonia.Threading.DispatcherPriority.Background, delegate { if (ReferenceEquals(_current, link.Item)) _sheetView.ShowGenealogyForBacklink(); });
        }

        /// <summary>Le lieu d'un événement (21/11) : sa carte s'ouvre, le repère
        /// ou la zone choisis.</summary>
        internal void OpenEventPlace(EventPlace place)
        {
            if (place == null || place.Map == null || _project == null || _project.FindById(place.Map.Id) == null) return;
            _binder.SelectItem(place.Map.Id);
            Ui.Post(Avalonia.Threading.DispatcherPriority.Background, delegate
            {
                if (!ReferenceEquals(_current, place.Map) || place.Map.Map == null) return;
                var marker = place.Marker == null ? null : place.Map.Map.FindMarker(place.Marker.Id);
                var zone = place.Zone == null ? null : place.Map.Map.FindZone(place.Zone.Id);
                if (zone != null || marker != null) _mapView.Reveal(zone, marker); // zoomé, filtres rallumés, zones alentour éclairées (21/11)
            });
        }

        /// <summary>Depuis une carte : l'événement posé sur un lieu s'ouvre dans sa frise.</summary>
        internal void OpenEventOfPlace(BinderItem timeline, string eventId)
        {
            if (timeline == null || _project == null || _project.FindById(timeline.Id) == null) return;
            _binder.SelectItem(timeline.Id);
            Ui.Post(Avalonia.Threading.DispatcherPriority.Background, delegate { if (ReferenceEquals(_current, timeline)) _timelineView.SelectEvent(eventId); });
        }

        /// <summary>Un lien de date cliqué : sa frise s'ouvre, à cette date.</summary>
        private bool FollowTimeLink(string target)
        {
            if (!TimeLinks.IsTimeLink(target)) return false;
            TimeSystem system;
            TimePoint point;
            var timeline = TimeLinks.Resolve(_project, target, out system, out point);
            if (timeline == null)
            {
                string title, notation;
                TimeLinks.Split(target, out title, out notation);
                MessageDialog.Show(this, "La frise « " + (title ?? "?") + " » de ce lien de date n'existe plus (renommée ou supprimée).",
                    "Lien de date", MessageButtons.OK, MessageIcon.Information);
                return true;
            }
            _binder.SelectItem(timeline.Id);
            if (point != null)
                Ui.Post(DispatcherPriority.Background, delegate
                {
                    if (_timelineView.IsVisible && _timelineView.ShowsItem(timeline)) _timelineView.GoTo(point);
                });
            return true;
        }

        /// <summary>Format › Lien vers la temporalité (Ctrl+!) : la fenêtre du
        /// lien de date, dans un écrit comme dans tout champ de fiche qui
        /// accepte un lien. Une notation sélectionnée (« E5.902 ») est lue
        /// d'office ; un lien de date sous le caret est proposé tel quel.</summary>
        private async void InsertTimeLinkInActive()
        {
            if (_project == null || (_editor.IsVisible == false && _sheetView.IsVisible == false)) return;
            if (Timelines.All(_project).Count == 0)
            {
                await MessageDialog.Show(this, "Un lien de date vise une frise : créez-en d'abord une (racine « Chronologie » de la Pile).",
                    "Lien vers la temporalité", MessageButtons.OK, MessageIcon.Information);
                return;
            }
            var sheet = _sheetView.IsVisible;
            if (sheet && !_sheetView.HasLinkTarget()) return;
            var existing = sheet ? _sheetView.CaptureLinkContext() : _editor.LinkAtCaret();
            if (!sheet) _editor.CaptureLinkContext();
            BinderItem timeline = null;
            string notation = "", text = "";
            var editing = false;
            if (existing != null && TimeLinks.IsTimeLink(existing.Target))
            {
                TimeSystem system;
                TimePoint point;
                string title;
                timeline = TimeLinks.Resolve(_project, existing.Target, out system, out point);
                TimeLinks.Split(existing.Target, out title, out notation);
                text = existing.Text == notation ? "" : existing.Text;
                editing = true;
            }
            else
            {
                text = (sheet ? _sheetView.SelectedBodyText() : _editor.SelectedPlainText()) ?? "";
                if (text.IndexOf('\n') >= 0 || text.IndexOf("]]", StringComparison.Ordinal) >= 0) text = "";
                TimePoint point;
                var last = _project.FindById(_lastTimeLinkTimeline);
                timeline = TimeLinks.MatchNotation(_project, text, last, out point);
                if (timeline != null) { notation = text.Trim(); text = ""; }
                else timeline = last;
            }
            var choice = await TimeLinkDialog.Ask(this, _project, timeline, notation, text, editing);
            if (choice == null) { _sheetView.ForgetLinkContext(); return; }
            var chosen = Timelines.FindByTitle(_project, choice.Timeline);
            if (chosen != null) _lastTimeLinkTimeline = chosen.Id;
            var target = TimeLinks.Target(choice.Timeline, choice.Notation);
            if (sheet) _sheetView.ApplyWikiLink(target, choice.Text);
            else _editor.ApplyWikiLink(target, choice.Text);
            Ui.Post(DispatcherPriority.Background, new Action(delegate
            {
                UpdateLinksPanel();
                if (_sheetView.IsVisible) _sheetView.RefreshEpoch(); // une date de naissance vient peut-être d'être liée
            }));
        }

        private string _lastTimeLinkTimeline; // la frise du dernier lien posé : proposée d'abord au suivant

        /// <summary>Sonde : le dialogue du lien de date comme par le raccourci.</summary>
        public void InsertTimeLinkPublic() { InsertTimeLinkInActive(); }

        /// <summary>Le bouton « Époque » de la bibliothèque : allumer (en réglant
        /// la frise et la date si rien n'est réglé), éteindre, ou régler.</summary>
        private async void ToggleEpoch(bool configure)
        {
            if (_project == null) return;
            if (_project.Epoch == null) _project.Epoch = new EpochState();
            TimeSystem system;
            BinderItem timeline;
            if (!configure && _project.Epoch.Enabled)
            {
                _project.Epoch.Enabled = false;
            }
            else
            {
                if (Timelines.All(_project).Count == 0)
                {
                    await MessageDialog.Show(this, "L'époque se lit sur une frise : créez-en d'abord une (racine « Chronologie » de la Pile).",
                        "Époque", MessageButtons.OK, MessageIcon.Information);
                    _sheetLibrary.RefreshEpoch();
                    return;
                }
                _project.Epoch.Enabled = true;
                var readable = Epochs.Current(_project, out system, out timeline) != null;
                if (configure || !readable)
                {
                    if (!readable) _project.Epoch.Enabled = false;
                    var was = _project.Epoch.Enabled;
                    if (!await EpochDialog.Ask(this, _project)) { _project.Epoch.Enabled = was && readable; _sheetLibrary.RefreshEpoch(); return; }
                }
            }
            MarkDirty();
            RefreshTimelineViews();
        }
    }
}
