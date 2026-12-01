using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text;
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
using Marabook.Settings;

namespace Marabook.App
{
    /// <summary>Les ÉCHANGES du b49 : les commentaires d'un document Word
    /// relu ramenés en annotations sur l'écrit ouvert, et l'extraction des
    /// personnages d'un texte importé (noms propres récurrents → fiches).</summary>
    public partial class MainWindow
    {
        // ------------------------------------------------------------ commentaires relus

        /// <summary>Fichier › Importer › Les commentaires d'un document relu :
        /// le .docx est lu, ses commentaires cherchent leur passage dans
        /// l'écrit ouvert (CommentMerge), le tout en un cran d'annulation.</summary>
        private async void ImportReviewedComments()
        {
            if (_project == null || _current == null || _current.Kind != ItemKind.Text) return;
            var dialogPath = await Ui.PickOpenFile(this, "Importer les commentaires d'un document relu", "Document Word relu (*.docx)|*.docx");
            if (dialogPath == null) return;
            List<Exchange.DocxComment> comments;
            try
            {
                Exchange.Docx.ImportWithComments(dialogPath, _project.Styles, out comments);
            }
            catch (Exception error)
            {
                MessageDialog.Show(this, "Lecture impossible :\n" + error.Message,
                    AppName, MessageButtons.OK, MessageIcon.Error);
                return;
            }
            if (comments.Count == 0)
            {
                MessageDialog.Show(this, "Ce document ne contient aucun commentaire.",
                    AppName, MessageButtons.OK, MessageIcon.Information);
                return;
            }
            CommitActive();
            var merged = PivotEdit.Clone(_current.Document);
            var result = Exchange.CommentMerge.Merge(merged, comments);
            _history.Run(new History.ReplaceDocumentAction(_current, merged, "commentaires importés"));

            var sb = new StringBuilder();
            sb.Append(result.Total == 1 ? "1 commentaire importé" : result.Total + " commentaires importés")
              .Append(" dans « ").Append(_current.Title).Append(" » :");
            if (result.Placed > 0)
                sb.Append("\n— ").Append(result.Placed).Append(result.Placed == 1 ? " posé sur son passage" : " posés sur leur passage");
            if (result.Fallback > 0)
                sb.Append("\n— ").Append(result.Fallback)
                  .Append(result.Fallback == 1 ? " posé en tête du paragraphe de même rang" : " posés en tête du paragraphe de même rang")
                  .Append(" (passage introuvable, cité dans l'annotation)");
            if (result.Lost > 0)
                sb.Append("\n— ").Append(result.Lost).Append(result.Lost == 1 ? " perdu" : " perdus").Append(" (l'écrit est vide)");
            if (!AppSettings.ShowAnnotations)
                sb.Append("\n\nLes annotations sont masquées : onglet Révision › « Afficher les annotations ».");
            sb.Append("\n\n" + Ui.ActionKeys("undo") + " pour annuler.");
            MessageDialog.Show(this, sb.ToString(), AppName, MessageButtons.OK, MessageIcon.Information);
        }

        // ------------------------------------------------------------ personnages

        /// <summary>Édition › Indexeur de noms propres (renommé le 22/09).</summary>
        private void ExtractCharacters(BinderItem item)
        {
            if (_project == null || item == null || item.Kind != ItemKind.Text) return;
            if (!Profiles.Enabled(Profiles.Sheets)) return; // profil sans fiches (1.1.0)
            CommitActive();
            OfferCharacters(new List<BinderItem> { item }, item.Title, true);
        }

        /// <summary>Les noms propres récurrents des textes, hors fiches
        /// existantes, proposés en fiches Personnage. explicit : dire quand
        /// il n'y a rien (l'import se tait).</summary>
        private async void OfferCharacters(List<BinderItem> texts, string sourceTitle, bool explicitRequest)
        {
            var sb = new StringBuilder();
            foreach (var text in texts)
                if (text != null && text.Document != null) sb.AppendLine(text.Document.ToPlainText());
            var engine = Correction.SpellDictionary.Default; // les noms communs en majuscule de titre tombent (1.0.5-a)
            var candidates = NameExtractor.Extract(sb.ToString(), KnownSheetNames(), NameExtractor.DefaultMinCount,
                engine == null ? (Func<string, bool>)null : delegate(string w) { return engine.Accepts(w); });
            if (candidates.Count == 0)
            {
                if (explicitRequest)
                    MessageDialog.Show(this,
                        "Aucun nom propre récurrent qui ne soit déjà une fiche.\n\n"
                        + "Un nom est retenu quand il revient au moins trois fois, dont deux hors début de phrase.",
                        AppName, MessageButtons.OK, MessageIcon.Information);
                return;
            }
            var chosen = await CharactersDialog.Ask(this, sourceTitle, candidates, _project.TopCategories(), PreferredCharacterCategory());
            if (chosen == null) return;
            CreateCharacterSheets(chosen);
        }

        /// <summary>Les noms déjà portés par les fiches (titre, Nom, Prénom, Alias).</summary>
        private List<string> KnownSheetNames()
        {
            var names = new List<string>();
            foreach (var item in _project.AllItems())
            {
                if (item.Kind != ItemKind.Sheet) continue;
                names.AddRange(Presence.NamesOf(item, _project.TemplateOf(item)));
                if (!names.Contains(item.Title)) names.Add(item.Title);
            }
            return names;
        }

        /// <summary>La catégorie proposée d'office : Personnage, sinon la première.</summary>
        private SheetCategory PreferredCharacterCategory()
        {
            foreach (var category in _project.SheetCategories)
                if (string.Equals(category.Name, "Personnage", StringComparison.CurrentCultureIgnoreCase)) return category;
            return _project.SheetCategories.Count > 0 ? _project.SheetCategories[0] : null;
        }

        /// <summary>Une fiche par nom, dans la catégorie choisie pour lui
        /// (22/09), en un cran d'annulation.</summary>
        private void CreateCharacterSheets(List<NameChoice> choices)
        {
            var sheets = _project.Category(Project.KeySheets);
            var items = new List<BinderItem>();
            foreach (var choice in choices)
            {
                var home = choice.Category ?? PreferredCharacterCategory();
                items.Add(new BinderItem
                {
                    Kind = ItemKind.Sheet,
                    Title = choice.Name,
                    CategoryId = home != null ? home.Id : null,
                    TemplateId = home != null ? home.TemplateId : null
                });
            }
            if (items.Count == 0) return;
            _history.Run(new History.AddItemsAction(sheets, items));
            MarkDirty();
            ScheduleAchievementCheck();
        }
    }
}
