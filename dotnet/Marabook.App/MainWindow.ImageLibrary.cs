using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;

using Marabook.Model;
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>MainWindow, partie « gestion des images » (lot E du chantier
    /// des images, 07/12/2026) : la fenêtre « Images du projet » (médiathèque
    /// et contrôle en amont), « remplacer partout », les images liées à leur
    /// fichier — poser un lien, voir qu'un fichier a changé, le reprendre.
    ///
    /// Tout remplacement passe par UNE action d'historique (ImageSwapAction) :
    /// il touche plusieurs éléments à la fois, il se défait d'un Ctrl+Z, et la
    /// vue ouverte se recharge si elle est touchée (OnImageSwapApplied).</summary>
    public partial class MainWindow
    {
        private ImageLibraryDialog _imageLibrary; // la fenêtre ouverte, ou null

        internal ImageLibraryDialog ImageLibraryForProbe { get { return _imageLibrary; } }

        /// <summary>Ouvre « Images du projet », sur la médiathèque ou sur le contrôle.</summary>
        internal void OpenImageLibrary(bool preflight)
        {
            if (_project == null) return;
            if (_imageLibrary != null) { _imageLibrary.ShowTab(preflight); _imageLibrary.Activate(); return; }
            CommitActive();
            var dialog = new ImageLibraryDialog(this, _project, new ImageLibraryDialog.Host
            {
                GoTo = GoToImage,
                ReplaceEverywhere = ReplaceImageEverywhere,
                UpdateLinks = delegate(IList<string> ids) { return UpdateLinkedImages(ids, false); },
                LinkTo = LinkImageToFile,
                Unlink = UnlinkImage,
                Save = SaveLibraryImage,
                Compose = ComposeForPreflight,
                Scope = _current == null ? null : _current.EnclosingBook()
            }, preflight);
            _imageLibrary = dialog;
            dialog.Closed += delegate { if (ReferenceEquals(_imageLibrary, dialog)) _imageLibrary = null; };
            Dialogs.ShowModal(dialog, this);
        }

        /// <summary>La composition d'un écrit pour le contrôle : telle que l'éditeur la montre.</summary>
        internal Print.Composition ComposeForPreflight(BinderItem text)
        {
            if (_project == null || text == null) return null;
            try
            {
                return Print.Composer.Compose(Links.Strip(text.Document), _project.Styles.EffectiveFor(text),
                    ImageLibrary.PageOf(text, _project), _project, new AvaloniaFontEngine());
            }
            catch (Exception) { return null; }
        }

        /// <summary>Ouvre l'écrit et sélectionne l'image (un résultat de la médiathèque ou du contrôle).</summary>
        internal void GoToImage(BinderItem item, TextRun run)
        {
            if (item == null || _project == null) return;
            _binder.SelectItem(item.Id);
            if (run == null || item.Kind != ItemKind.Text) return;
            Ui.Post(DispatcherPriority.Background, new Action(delegate
            {
                if (_current != item || !_editor.IsVisible) return;
                if (_editor.Composed.SelectImageRun(run)) _editor.FocusEditor();
            }));
        }

        // ============================================================ remplacer partout

        /// <summary>« Remplacer partout… » : un fichier choisi prend la place
        /// de cette image dans tout le projet. Vrai si quelque chose a changé.</summary>
        private async Task<bool> ReplaceImageEverywhere(string id)
        {
            if (_project == null || _project.ReadOnlyNewerFormat || _project.FindImage(id) == null) return false;
            var owner = _imageLibrary != null ? (Window)_imageLibrary : this;
            var path = await Ui.PickOpenFile(owner, "Remplacer l'image partout", ImageFileFilter());
            if (path == null || _project == null) return false;
            try
            {
                var file = new FileInfo(path);
                if (file.Length > Exchange.ImportedImages.MaxBytes)
                    throw new InvalidOperationException("image de plus de 150 Mo — réduisez-la d'abord.");
                return ReplaceImageEverywhereWith(id, File.ReadAllBytes(path), Path.GetExtension(path), Path.GetFileName(path),
                    AppSettings.LinkImages ? path : null, "Image remplacée");
            }
            catch (Exception error)
            {
                await MessageDialog.Show(owner, "Impossible de remplacer l'image :\n" + error.Message, AppName, MessageButtons.OK, MessageIcon.Warning);
                return false;
            }
        }

        private static string ImageFileFilter()
        {
            return "Images|" + string.Join(";", Exchange.ImportedImages.Patterns());
        }

        /// <summary>Le remplacement lui-même (la sonde le joue sans sélecteur de
        /// fichier). Une image qui sert dans un écrit entre FIDÈLE ; une image
        /// qui ne sert qu'aux fiches et aux tuiles est optimisée, comme à son
        /// import. linkPath : le fichier à lier à la nouvelle image, ou null.
        /// Lève une exception si le fichier n'est pas une image lisible.</summary>
        internal bool ReplaceImageEverywhereWith(string id, byte[] bytes, string extension, string name, string linkPath, string label)
        {
            if (_project == null || _project.ReadOnlyNewerFormat) return false;
            var old = _project.FindImage(id);
            if (old == null) return false;
            CommitActive();
            var newId = ImportForSwap(id, bytes, extension);
            var fresh = _project.FindImage(newId);
            if (linkPath != null) ImageLinks.Link(fresh, linkPath);
            if (newId == id) return false; // les mêmes octets : rien à remplacer
            int width, height;
            fresh.TryGetSize(out width, out height);
            var swap = ImageSwap.Plan(_project, id, newId, name, width, height);
            if (swap.Uses == 0) return false;
            _history.Run(new History.ImageSwapAction(_project, swap, label, name));
            return true;
        }

        /// <summary>Fait entrer au magasin le fichier qui remplace une image, et rend son identifiant.</summary>
        private string ImportForSwap(string id, byte[] bytes, string extension)
        {
            var advice = ImageImport.UnreadableAdvice(bytes);
            if (advice != null) throw new InvalidOperationException(advice);
            var faithful = false;
            foreach (var entry in ImageLibrary.Inventory(_project))
                if (entry.Id == id) { faithful = entry.InTexts || entry.Unused; break; }
            var kept = faithful ? ImageImport.Keep(bytes, extension) : ImageImport.Optimize(bytes, extension);
            int width, height;
            if (kept == null || kept.Bytes == null || !Platform.Images.TryGetSize(kept.Bytes, out width, out height))
                throw new InvalidOperationException("ce fichier n'est pas une image lisible.");
            return _project.AddImage(kept.Bytes, kept.Extension, kept.Original, kept.OriginalExtension);
        }

        /// <summary>Un remplacement d'image vient d'être posé, défait ou refait.</summary>
        private void OnImageSwapApplied(History.ImageSwapAction swap, bool undone)
        {
            MarkDirty();
            if (_current != null && swap.Touches(_current))
            {
                if (_current.Kind == ItemKind.Sheet && _sheetView.IsVisible) _sheetView.ReloadAfterHistory();
                else ReloadCurrentView();
            }
            if (_sheetLibrary.IsVisible) _sheetLibrary.Refresh();
            _binder.Rebuild();
            UpdateInspector();
            if (_imageLibrary != null) _imageLibrary.Reload();
            var where = swap.Uses == 1 ? "1 endroit" : swap.Uses + " endroits";
            ShowToast(null, undone ? "Remplacement annulé" : swap.Label, string.IsNullOrEmpty(swap.Name) ? null : swap.Name,
                (undone ? "L'image d'avant est revenue à " : "Remplacée à ") + where + " du projet." + (undone ? "" : " " + Ui.ActionKeys("undo") + " rend l'image d'avant."), 5, false);
        }

        // ============================================================ images liées

        /// <summary>« Lier à un fichier… » / « Relier… » : le fichier choisi
        /// devient la source de l'image. S'il est différent de l'image du
        /// projet, il la remplace partout — c'est sa nouvelle version.</summary>
        private async void LinkImageToFile(string id)
        {
            if (_project == null || _project.ReadOnlyNewerFormat) return;
            var image = _project.FindImage(id);
            if (image == null) return;
            var owner = _imageLibrary != null ? (Window)_imageLibrary : this;
            var path = await Ui.PickOpenFile(owner, "Lier l'image à un fichier", ImageFileFilter());
            if (path == null || _project == null) return;
            try
            {
                if (new FileInfo(path).Length > Exchange.ImportedImages.MaxBytes)
                    throw new InvalidOperationException("image de plus de 150 Mo — réduisez-la d'abord.");
                LinkImageWith(id, path);
            }
            catch (Exception error)
            {
                await MessageDialog.Show(owner, "Impossible de lier l'image :\n" + error.Message, AppName, MessageButtons.OK, MessageIcon.Warning);
            }
        }

        /// <summary>Lie l'image à ce fichier (la sonde le joue sans sélecteur). Vrai si le fichier a remplacé l'image.</summary>
        internal bool LinkImageWith(string id, string path)
        {
            var replaced = ReplaceImageEverywhereWith(id, File.ReadAllBytes(path), Path.GetExtension(path), null, path, "Image liée");
            if (!replaced)
            {
                // Le fichier EST l'image du projet : seul le lien se pose.
                ImageLinks.Link(_project.FindImage(id), path);
                AfterLinkChange();
            }
            return replaced;
        }

        private void UnlinkImage(string id)
        {
            if (_project == null || _project.ReadOnlyNewerFormat) return;
            var image = _project.FindImage(id);
            if (image == null || !image.IsLinked) return;
            ImageLinks.Unlink(image);
            AfterLinkChange();
        }

        private void AfterLinkChange()
        {
            MarkDirty();
            _linkNoticeKey = null;
            RefreshInspectorImageSize();
            if (_imageLibrary != null) _imageLibrary.Reload();
        }

        /// <summary>Reprend les fichiers liés de ces images, tels qu'ils sont
        /// maintenant. Un fichier dont seule la date a changé garde son image :
        /// le lien est simplement remis à jour. notify : dire à l'auteur ce qui
        /// n'a pas pu être repris. Rend le nombre d'images reprises.</summary>
        internal int UpdateLinkedImages(IList<string> ids, bool notify)
        {
            if (_project == null || _project.ReadOnlyNewerFormat || ids == null) return 0;
            var updated = 0;
            var failed = new List<string>();
            foreach (var id in ids)
            {
                var image = _project.FindImage(id);
                if (image == null || !image.IsLinked) continue;
                var path = image.LinkPath;
                try
                {
                    var file = new FileInfo(path);
                    if (!file.Exists) throw new FileNotFoundException("fichier introuvable");
                    if (file.Length > Exchange.ImportedImages.MaxBytes) throw new InvalidOperationException("image de plus de 150 Mo");
                    if (ReplaceImageEverywhereWith(id, File.ReadAllBytes(path), Path.GetExtension(path), null, path, "Image liée mise à jour")) updated++;
                    else ImageLinks.Link(image, path); // mêmes octets : la date seule avait bougé
                }
                catch (Exception error) { failed.Add(Path.GetFileName(path) + " (" + error.Message + ")"); }
            }
            AfterLinkChange();
            if (failed.Count > 0 && notify)
                ShowToast(null, "Images liées", TimeSystem.Count(failed.Count, "fichier n'a pas pu être repris", "fichiers n'ont pas pu être repris"), string.Join("\n", failed.ToArray()), 9);
            else if (failed.Count > 0 && _imageLibrary != null)
                MessageDialog.Show(_imageLibrary, TimeSystem.Count(failed.Count, "fichier n'a pas pu être repris", "fichiers n'ont pas pu être repris") + " :\n" + string.Join("\n", failed.ToArray()),
                    AppName, MessageButtons.OK, MessageIcon.Warning);
            return updated;
        }

        private string _linkNoticeKey; // les images signalées la dernière fois : un toast par changement, pas par retour dans la fenêtre

        /// <summary>La fenêtre reprend la main, ou un projet vient de s'ouvrir :
        /// des fichiers liés ont-ils changé ? Si oui, un toast propose de les
        /// reprendre — une fois par jeu de fichiers changés. Rien n'est repris
        /// tout seul : c'est l'auteur qui décide.</summary>
        private void CheckImageLinks()
        {
            if (_project == null || _project.ReadOnlyNewerFormat || !ImageLinks.Any(_project) || _imageLibrary != null) return;
            List<string> changed;
            try { changed = ImageLinks.ChangedIds(_project); }
            catch (Exception) { return; }
            if (changed.Count == 0) { _linkNoticeKey = null; return; }
            changed.Sort(string.CompareOrdinal);
            var key = "";
            foreach (var id in changed)
            {
                long time, size;
                ImageLinks.Stamp(_project.FindImage(id).LinkPath, out time, out size);
                key += id + ":" + time + ":" + size + ";";
            }
            if (key == _linkNoticeKey) return;
            _linkNoticeKey = key;
            var names = new List<string>();
            foreach (var id in changed)
            {
                var name = Path.GetFileName(_project.FindImage(id).LinkPath);
                if (names.Count < 3) names.Add("« " + name + " »");
            }
            var list = string.Join(", ", names.ToArray()) + (changed.Count > 3 ? " et " + (changed.Count - 3) + (changed.Count - 3 > 1 ? " autres" : " autre") : "");
            var ids = changed.ToArray();
            ShowNotice(NoticeToast.Build("image-square-bold",
                changed.Count == 1 ? "Une image liée a changé" : changed.Count + " images liées ont changé",
                list + (changed.Count == 1 ? " a été modifiée" : " ont été modifiées") + " sur le disque depuis leur dernière prise. "
                + "Mettre à jour reprend " + (changed.Count == 1 ? "le fichier" : "les fichiers") + " partout où l'image est posée ; " + Ui.ActionKeys("undo") + " rend l'image d'avant.",
                "Mettre à jour", delegate { UpdateLinkedImages(ids, true); },
                "Voir…", delegate { OpenImageLibrary(false); }));
        }

        internal int ChangedImageLinksForProbe { get { return _project == null ? 0 : ImageLinks.ChangedIds(_project).Count; } }
        internal void CheckImageLinksForProbe() { CheckImageLinks(); }
        internal string LinkNoticeKeyForProbe { get { return _linkNoticeKey; } }

        /// <summary>Une image vient d'entrer dans un écrit depuis ce fichier : le lien se pose si l'auteur l'a voulu (Préférences).</summary>
        internal static void NoteImageSource(Project project, string imageId, string path)
        {
            if (!AppSettings.LinkImages || project == null || string.IsNullOrEmpty(path)) return;
            var image = project.FindImage(imageId);
            if (image != null) ImageLinks.Link(image, path);
        }

        private async void SaveLibraryImage(string id)
        {
            var image = _project == null ? null : _project.FindImage(id);
            if (image == null || image.Bytes == null) return;
            var name = "";
            foreach (var entry in ImageLibrary.Inventory(_project)) if (entry.Id == id) { name = entry.Name; break; }
            SaveImageToDisk(new SelectedImageInfo { Bytes = image.Bytes, Extension = image.Extension, Name = name });
            await Task.CompletedTask;
        }
    }
}
