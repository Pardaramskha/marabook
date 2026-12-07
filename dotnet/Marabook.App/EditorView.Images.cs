using System;
using System.Collections.Generic;
using Avalonia.Platform.Storage;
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
    /// <summary>Ce que le rail Général montre d'une image sélectionnée
    /// (refonte des images, 0.50.0) : nom, taille affichée, pixels, format,
    /// poids — et ses octets pour « Enregistrer l'image… ».</summary>
    public sealed class SelectedImageInfo
    {
        public string Name;
        public double WidthPx, HeightPx; // taille affichée (px WPF)
        public int PixelWidth, PixelHeight;
        public string Extension;         // ".png"…
        public byte[] Bytes;
        public string Id;
        public bool HasPrintOriginal;    // un TIFF CMJN gardé à côté d'elle pour l'imprimeur (A8, 06/12)
        public ProjectImage Stored;      // l'image du magasin (son lien de fichier, lot E, 07/12) ; null pour un emplacement ou un bloc

        // ---- lot B (05/12)
        public TextRun Run;              // le run de l'image : le panneau sait si c'est toujours la même
        public ImageLayout Layout;       // son placement (jamais null)
        public double ContentWidthPx;    // la largeur à laquelle l'image ENTIÈRE est rendue (un cadre peut la rogner)
        public double X, Y;              // le coin du cadre dans la zone de texte de sa page, en px
        public bool Attached;            // elle suit sa ligne : son ordonnée ne se règle pas
        public bool ContentMode;         // le recadrage est allumé
        public bool ReadOnly;

        // ---- lot C (05/12)
        public int Count = 1;            // les images sélectionnées (Ctrl + clic en ajoute)
        public bool Fixed;               // hors-texte, dans la ligne : la composition tient sa place
        public int Figure;               // son numéro de figure (0 = non numérotée)
        public double AreaLeft, AreaTop; // le coin de la zone de texte de sa page, en px de page
        public double PageWidthPx, PageHeightPx;

        // ---- lot D (05/12)
        public int Columns = 1;          // les colonnes du texte qui porte l'image

        /// <summary>Les ppp effectifs : ses pixels sur la taille à laquelle
        /// elle s'imprime (lot A des images, 05/12) ; 0 = inconnue.</summary>
        public double Ppi { get { return IsVector ? 0 : ImageQuality.EffectivePpi(PixelWidth, ContentWidthPx > 0 ? ContentWidthPx : WidthPx); } }

        /// <summary>Un dessin vectoriel (SVG) : net à toute taille, il n'a pas de résolution (A5 bis, 06/12).</summary>
        public bool IsVector { get { return VectorImage.IsSvg(Bytes); } }
    }

    /// <summary>EditorView, partie « images » (0.50.0) : l'onglet Image du
    /// ruban — insérer (grand carré), alignement horizontal et vertical,
    /// habillage, placement libre et grille — sa synchronisation avec
    /// l'image sélectionnée, et ce que le rail en montre.</summary>
    public partial class EditorView
    {
        private ToggleButton _imgAlignLeft, _imgAlignCenter, _imgAlignRight;
        private ToggleButton _imgTop, _imgMiddle, _imgBottom;
        private ToggleButton _imgExclude, _imgWrap;
        private ToggleButton _imgFree, _imgGrid;

        /// <summary>L'image sélectionnée dans la surface a changé (le rail
        /// Général remplace son contenu par les propriétés de l'image).</summary>
        public event Action ImageSelectionChanged;

        /// <summary>L'image sélectionnée a été déplacée ou redimensionnée (le
        /// rail met sa taille affichée à jour sans se reconstruire).</summary>
        public event Action ImageChanged;

        /// <summary>« Enregistrer l'image… » (menu contextuel de l'image) : la
        /// coquille enregistre les octets de l'image sélectionnée.</summary>
        public event Action ImageSaveRequested;

        // L'onglet Image s'ouvre à la sélection d'une image (0.50.0, façon
        // onglet contextuel de Word) et l'onglet d'avant revient à la
        // désélection — s'il est toujours sur Image.
        private TabControl _ribbonTabs;
        private int _tabBeforeImage = -1;
        private const int ImageTabIndex = 1;

        private void FollowImageSelection()
        {
            if (_ribbonTabs == null || !ComposedActive) return;
            if (_composed.SelectedImage != null)
            {
                if (_ribbonTabs.SelectedIndex == ImageTabIndex) return;
                _tabBeforeImage = _ribbonTabs.SelectedIndex;
                _ribbonTabs.SelectedIndex = ImageTabIndex;
                return;
            }
            if (_tabBeforeImage < 0) return;
            if (_ribbonTabs.SelectedIndex == ImageTabIndex) _ribbonTabs.SelectedIndex = _tabBeforeImage;
            _tabBeforeImage = -1;
        }

        /// <summary>Onglet « Image », entre Texte et Insertion : insérer en
        /// grand carré ; alignement (gauche/centre/droite en haut, haut/
        /// centre/bas de la zone de texte en bas) ; positionnement (texte
        /// au-dessus et en dessous, ou de part et d'autre) ; placement libre
        /// et grille de placement, bascules à texte superposées.</summary>
        private Control BuildImageTab()
        {
            var panel = TabPanel();
            var insert = BigSquare("image-square-bold", "Insérer une image",
                "Insère une image du disque (PNG, JPEG, TIFF, WebP, GIF, BMP) au curseur, gardée à sa pleine définition — "
                + "affichée à la largeur de la colonne si elle dépasse ; poignées pour la redimensionner (Maj : proportions libres), "
                + "glisser pour la déplacer");
            insert.Click += delegate { InsertImage(); };
            panel.Children.Add(insert);
            // LA MOSAÏQUE (lot D, 05/12) : plusieurs fichiers d'un coup, rangés en rangées.
            var mosaic = OneLine("grid", "Mosaïque",
                "Insère plusieurs images d'un coup, rangées en mosaïque sous la ligne du curseur : chacune garde ses proportions, "
                + "chaque rangée remplit la largeur de la zone de texte. Elles restent des images ordinaires, à reprendre une à une");
            mosaic.Tag = "image-mosaic-insert";
            mosaic.Click += delegate { InsertMosaic(); };
            // LES EMPLACEMENTS (lot D, 05/12) : des cadres vides rangés selon un gabarit, à remplir ensuite.
            var slots = OneLine("blueprint-bold", "Emplacements",
                "Pose des emplacements d'image vides, rangés selon un gabarit, sous la ligne du curseur : la page se met en place avant les images. "
                + "Déposez ensuite un fichier sur un emplacement, ou double-cliquez-le, pour le remplir ; un emplacement resté vide ne s'imprime pas");
            slots.Tag = "image-slots-insert";
            var slotsMenu = new ContextMenu { Placement = PlacementMode.Bottom, PlacementTarget = slots };
            slots.ContextMenu = slotsMenu;
            foreach (var preset in ImageMosaic.Presets)
            {
                var id = preset.Id;
                var entry = new MenuItem { Header = preset.Name, Tag = "image-slots-" + id };
                entry.Click += delegate { InsertImageSlots(id); };
                slotsMenu.Items.Add(entry);
            }
            slots.Click += delegate { Ui.ShowMenu(slotsMenu, slots); };
            panel.Children.Add(Stacked(mosaic, slots));
            panel.Children.Add(VerticalRuleTall());

            // Alignement : deux rangées de trois bascules.
            var alignRows = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var alignTop = RibbonRow();
            var alignBottom = RibbonRow();
            alignRows.Children.Add(alignTop);
            alignRows.Children.Add(alignBottom);
            _imgAlignLeft = IconToggle("align-left", "Image à gauche de la zone de texte");
            _imgAlignCenter = IconToggle("align-center", "Image centrée");
            _imgAlignRight = IconToggle("align-left", "Image à droite de la zone de texte");
            // Pas d'icône « droite » dans le jeu : la gauche, en miroir.
            var rightIcon = _imgAlignRight.Content as Control;
            if (rightIcon != null) rightIcon.RenderTransform = new ScaleTransform(-1, 1);
            _imgAlignLeft.Click += delegate { AlignImage("left", null, _imgAlignLeft); };
            _imgAlignCenter.Click += delegate { AlignImage("center", null, _imgAlignCenter); };
            _imgAlignRight.Click += delegate { AlignImage("right", null, _imgAlignRight); };
            alignTop.Children.Add(_imgAlignLeft);
            alignTop.Children.Add(_imgAlignCenter);
            alignTop.Children.Add(_imgAlignRight);
            _imgTop = IconToggle("vertical-top", "Image en haut de la page (collée à la zone de texte)");
            _imgMiddle = IconToggle("vertical-center", "Image au centre de la page");
            _imgBottom = IconToggle("vertical-bottom", "Image en bas de la page (collée à la zone de texte)");
            _imgTop.Click += delegate { AlignImage(null, "top", _imgTop); };
            _imgMiddle.Click += delegate { AlignImage(null, "center", _imgMiddle); };
            _imgBottom.Click += delegate { AlignImage(null, "bottom", _imgBottom); };
            alignBottom.Children.Add(_imgTop);
            alignBottom.Children.Add(_imgMiddle);
            alignBottom.Children.Add(_imgBottom);
            panel.Children.Add(alignRows);
            panel.Children.Add(VerticalRuleTall());

            // Positionnement : l'habillage, deux bascules exclusives.
            _imgExclude = OneLineToggle("image-exclude", "Texte au-dessus et en dessous",
                "Le texte s'écarte de l'image : au-dessus et en dessous, jamais à côté");
            _imgWrap = OneLineToggle("image-wrap", "Texte de part et d'autre",
                "Le texte coule de part et d'autre de l'image, dans les limites de la zone de texte");
            _imgExclude.Click += delegate
            {
                if (ComposedActive) _composed.SetSelectedImageWrap(ImageLayout.WrapExclude);
                SyncImageTab();
            };
            _imgWrap.Click += delegate
            {
                if (ComposedActive) _composed.SetSelectedImageWrap(ImageLayout.WrapAround);
                SyncImageTab();
            };
            panel.Children.Add(Stacked(_imgExclude, _imgWrap));
            panel.Children.Add(VerticalRuleTall());

            // Placement libre et grille de placement.
            _imgFree = OneLineToggle("free-placement", "Placement libre",
                "L'image peut sortir de la zone de texte, jusqu'aux bords de la page");
            _imgGrid = OneLineToggle("grid", "Grille de placement",
                "Une grille de 0,5 cm sur la page de l'image, qui aimante ses déplacements ; "
                + "les repères du centre de la page en couleur");
            _imgFree.Click += delegate
            {
                if (ComposedActive) _composed.SetSelectedImageFree(_imgFree.IsChecked == true);
                SyncImageTab();
            };
            _imgGrid.IsChecked = Settings.AppSettings.ImageGrid;
            _imgGrid.Click += delegate
            {
                if (ComposedActive) _composed.SetImageGrid(_imgGrid.IsChecked == true);
                else Settings.AppSettings.ImageGrid = _imgGrid.IsChecked == true;
            };
            panel.Children.Add(Stacked(_imgFree, _imgGrid));

            // LA GESTION DES IMAGES (lot E, 07/12) : la médiathèque du projet et le contrôle avant l'impression.
            // Deux petits carrés, l'un sur l'autre : le ruban tient encore sur une rangée dans une fenêtre de 1 400 px.
            var library = IconButton("image-square-bold",
                "Images du projet — la médiathèque : toutes les images, où elles servent, leur poids, leur résolution, et « Remplacer partout »");
            library.Tag = "image-library";
            library.Click += delegate { var handler = ImageLibraryRequested; if (handler != null) handler(false); };
            var preflight = IconButton("list-check",
                "Contrôle des images — ce qui poserait un problème à l'impression ou à la publication : basse définition, image coupée ou sans fond perdu, "
                + "texte alternatif manquant, fichier lié modifié…");
            preflight.Tag = "image-preflight";
            preflight.Click += delegate { var handler = ImageLibraryRequested; if (handler != null) handler(true); };
            panel.Children.Add(Stacked(library, preflight));
            SyncImageTab();
            return panel;
        }

        private void AlignImage(string horizontal, string vertical, ToggleButton source)
        {
            if (ComposedActive) _composed.AlignSelectedImage(horizontal, vertical);
            SyncImageTab();
        }

        /// <summary>Les boutons de l'onglet Image suivent l'image sélectionnée :
        /// inertes sans image, cochés selon l'alignement qu'elle traduit,
        /// son habillage et son placement.</summary>
        private void SyncImageTab()
        {
            if (_imgAlignLeft == null) return;
            string horizontal = null, vertical = null, wrap = null;
            var free = false;
            var selected = ComposedActive && _item != null
                && _composed.SelectedImageState(out horizontal, out vertical, out wrap, out free);
            foreach (var button in new[] { _imgAlignLeft, _imgAlignCenter, _imgAlignRight, _imgTop, _imgMiddle, _imgBottom, _imgExclude, _imgWrap, _imgFree })
                button.IsEnabled = selected;
            _imgAlignLeft.IsChecked = selected && horizontal == "left";
            _imgAlignCenter.IsChecked = selected && horizontal == "center";
            _imgAlignRight.IsChecked = selected && horizontal == "right";
            _imgTop.IsChecked = selected && vertical == "top";
            _imgMiddle.IsChecked = selected && vertical == "center";
            _imgBottom.IsChecked = selected && vertical == "bottom";
            _imgExclude.IsChecked = selected && (wrap == null || wrap == ImageLayout.WrapExclude);
            _imgWrap.IsChecked = selected && wrap == ImageLayout.WrapAround;
            _imgFree.IsChecked = selected && free;
            _imgGrid.IsChecked = Settings.AppSettings.ImageGrid;
        }

        /// <summary>Les propriétés de l'image sélectionnée pour le rail, ou
        /// null sans image sélectionnée.</summary>
        public SelectedImageInfo SelectedImageInfo()
        {
            if (!ComposedActive || _item == null) return null;
            int pageIndex;
            var placed = _composed.SelectedPlacedImage(out pageIndex);
            var run = _composed.SelectedImage;
            if (placed == null || run == null) return null;
            var stored = _project == null ? null : _project.FindImage(run.ImageId);
            var composition = _composed.CurrentComposition;
            var info = new SelectedImageInfo
            {
                Name = run.Image == null ? null : run.Image.Name,
                WidthPx = placed.Rect.Width,
                HeightPx = placed.Rect.Height,
                Extension = stored == null ? null : stored.Extension,
                Bytes = stored == null ? null : stored.Bytes,
                HasPrintOriginal = stored != null && stored.HasOriginal,
                Stored = stored,
                Id = run.ImageId,
                Run = run,
                Layout = run.Image ?? new ImageLayout(),
                ContentWidthPx = placed.ContentWidth,
                X = composition == null ? 0 : placed.Rect.X - composition.LeftPxFor(pageIndex),
                Y = composition == null ? 0 : placed.Rect.Y - composition.TopPx,
                Attached = placed.Attached,
                Count = _composed.SelectedImageCount,
                Fixed = placed.Fixed,
                Figure = placed.Figure,
                AreaLeft = composition == null ? 0 : composition.LeftPxFor(pageIndex),
                AreaTop = composition == null ? 0 : composition.TopPx,
                PageWidthPx = composition == null ? 0 : composition.PageWidthPx,
                Columns = composition == null ? 1 : composition.Setup.ColumnCount,
                PageHeightPx = composition == null ? 0 : composition.PageHeightPx,
                ContentMode = _composed.ImageContentMode,
                ReadOnly = _composed.ReadOnly,
                // Les VRAIES dimensions du fichier, lues par le compositeur dans son en-tête : rien
                // n'est décodé ici (le panneau s'ouvre même pendant que l'image se charge).
                PixelWidth = placed.PixelWidth,
                PixelHeight = placed.PixelHeight
            };
            return info;
        }

        // ---- lot B (05/12) : le panneau « Image » du rail agit par ici.

        /// <summary>Double-clic sur une image, ou « Réglages de l'image… » : le rail ouvre son panneau.</summary>
        public event Action ImageActivated;

        /// <summary>« Images du projet » / « Contrôle des images » du ruban (lot E, 07/12) ; vrai = sur le contrôle.</summary>
        public event Action<bool> ImageLibraryRequested;

        /// <summary>Une image est sélectionnée dans l'écrit (l'onglet « Image » du rail est disponible).</summary>
        public bool HasSelectedImage
        {
            get { return ComposedActive && _item != null && _composed.SelectedImage != null; }
        }

        public bool EditSelectedImage(Action<ImageLayout> change, string key = null)
        {
            return ComposedActive && _composed.EditSelectedImage(change, key);
        }

        public bool ImageContentMode
        {
            get { return ComposedActive && _composed.ImageContentMode; }
            set { if (ComposedActive) _composed.ImageContentMode = value; }
        }

        public void SetSelectedImageWrap(string wrap)
        {
            if (ComposedActive) _composed.SetSelectedImageWrap(wrap);
        }

        public void SetSelectedImageFree(bool free)
        {
            if (ComposedActive) _composed.SetSelectedImageFree(free);
        }

        /// <summary>Aligne la sélection d'images (lot C) : seule, sur la zone de texte ; à plusieurs, entre elles.</summary>
        public bool AlignImages(string edge)
        {
            return ComposedActive && _composed.AlignImages(edge);
        }

        /// <summary>Range les images sélectionnées en mosaïque (lot D) : « rows » ou « grid ».</summary>
        public bool ArrangeMosaic(string mode)
        {
            return ComposedActive && _composed.ArrangeMosaic(mode);
        }

        /// <summary>Pose un bloc de texte au curseur (lot D) : attaché à sa ligne, à la
        /// largeur de la zone de texte (de la colonne), son texte d'exemple à remplacer.</summary>
        public bool InsertTextBlock(string kind)
        {
            if (_item == null || _project == null || !ComposedActive || _composed.ReadOnly) return false;
            _composed.InsertImageAtCaret(new TextRun
            {
                ImageId = ImageLayout.BlockId,
                Image = new ImageLayout { Framed = true, BlockKind = kind, Text = TextBlocks.Sample(kind), Name = TextBlocks.KindName(kind) }
            });
            _composed.FocusSurface();
            var activated = ImageActivated;
            if (activated != null) activated();
            return true;
        }

        /// <summary>Pose les emplacements vides d'un gabarit au curseur (lot D).</summary>
        public bool InsertImageSlots(string presetId)
        {
            if (_item == null || _project == null || !ComposedActive) return false;
            var placed = _composed.InsertSlots(presetId) > 0;
            if (placed) _composed.FocusSurface();
            return placed;
        }

        /// <summary>« Mosaïque » du ruban : plusieurs fichiers choisis d'un coup, rangés au curseur.</summary>
        public async void InsertMosaic()
        {
            if (_item == null || _project == null || !ComposedActive) return;
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Insérer une mosaïque d'images",
                AllowMultiple = true,
                FileTypeFilter = new[] { new FilePickerFileType("Images") { Patterns = Exchange.ImportedImages.Patterns() } }
            });
            if (picked == null || picked.Count == 0 || _item == null || _project == null || !ComposedActive) return;
            var files = new List<string>();
            foreach (var file in picked)
            {
                var path = file.TryGetLocalPath();
                if (path != null) files.Add(path);
            }
            try
            {
                var placed = _composed.InsertMosaic(files.ToArray());
                if (placed == 0)
                    MessageDialog.Show(Ui.OwnerOf(this), "Aucune de ces images n'a pu être lue.", "Marabook", MessageButtons.OK, MessageIcon.Warning);
                _composed.FocusSurface();
            }
            catch (Exception error)
            {
                MessageDialog.Show(Ui.OwnerOf(this), "Impossible d'insérer la mosaïque : " + error.Message, "Marabook", MessageButtons.OK, MessageIcon.Warning);
            }
        }

        /// <summary>Répartit trois images ou plus à intervalles égaux (lot C).</summary>
        public bool DistributeImages(bool horizontal)
        {
            return ComposedActive && _composed.DistributeImages(horizontal);
        }

        /// <summary>« Remplacer l'image… » : un autre fichier prend la place de
        /// l'image sélectionnée, qui garde son placement (cadre, rognage, légende).</summary>
        public async void ReplaceSelectedImage()
        {
            if (_item == null || _project == null || !ComposedActive || _composed.SelectedImage == null || _composed.ReadOnly) return;
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            var picked = await top.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = "Remplacer l'image",
                AllowMultiple = false,
                FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType("Images") { Patterns = Exchange.ImportedImages.Patterns() } }
            });
            var fileName = picked == null || picked.Count == 0 ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(picked[0]);
            if (fileName == null || _item == null || _project == null) return;
            try
            {
                var file = new System.IO.FileInfo(fileName);
                if (file.Length > Exchange.ImportedImages.MaxBytes)
                    throw new InvalidOperationException("image de plus de 150 Mo — réduisez-la d'abord.");
                if (ReplaceSelectedImageWith(System.IO.File.ReadAllBytes(fileName), System.IO.Path.GetExtension(fileName), System.IO.Path.GetFileName(fileName))
                    && _composed.SelectedImage != null)
                    MainWindow.NoteImageSource(_project, _composed.SelectedImage.ImageId, fileName);
            }
            catch (Exception error)
            {
                MessageDialog.Show(Ui.OwnerOf(this), "Impossible de remplacer l'image :\n" + error.Message,
                    "Marabook", MessageButtons.OK, MessageIcon.Warning);
            }
        }

        /// <summary>Le remplacement lui-même (la sonde le joue sans sélecteur de fichier).</summary>
        internal bool ReplaceSelectedImageWith(byte[] bytes, string extension, string name)
        {
            if (_project == null || !ComposedActive) return false;
            if (ImageImport.UnreadableAdvice(bytes) != null) throw new InvalidOperationException(ImageImport.UnreadableAdvice(bytes));
            var kept = ImageImport.Keep(bytes, extension);
            int width, height;
            if (kept == null || kept.Bytes == null || !Platform.Images.TryGetSize(kept.Bytes, out width, out height))
                throw new InvalidOperationException("ce fichier n'est pas une image lisible.");
            return _composed.ReplaceSelectedImage(_project.AddImage(kept.Bytes, kept.Extension, kept.Original, kept.OriginalExtension), name);
        }

        /// <summary>Ramène l'image sélectionnée à 300 ppp (le bouton du rail).</summary>
        public bool FitSelectedImageToPrint()
        {
            return ComposedActive && _composed.FitSelectedImageToPrint();
        }

        /// <summary>Renomme l'image sélectionnée (le champ du rail).</summary>
        public void RenameSelectedImage(string name)
        {
            if (ComposedActive) _composed.RenameSelectedImage(name);
        }
    }
}
