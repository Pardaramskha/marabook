using System;
using System.Collections.Generic;
using Marabook.Model;

namespace Marabook.Persistence
{
    /// <summary>Le JSON des relectures (2.0.0) : fiches, réponses, envois,
    /// retours — la même écriture dans le .plot (reviews/reviews.json), le
    /// .beta et le .loupe. Chaque clé est omise à sa valeur d'office ; une clé
    /// inconnue est ignorée ; rien n'est jamais réutilisé pour un autre sens.</summary>
    public static class ReviewJson
    {
        // ------------------------------------------------------------ la fiche

        public static Dictionary<string, object> BuildSheet(ReviewSheet sheet)
        {
            var node = new Dictionary<string, object>();
            node["id"] = sheet.Id;
            node["name"] = sheet.Name ?? "";
            if (!string.IsNullOrEmpty(sheet.Description)) node["description"] = sheet.Description;
            var blocks = new List<object>();
            foreach (var block in sheet.Blocks)
            {
                var b = new Dictionary<string, object>();
                b["id"] = block.Id;
                b["kind"] = block.Kind ?? ReviewBlockKind.Text;
                b["title"] = block.Title ?? "";
                if (!string.IsNullOrEmpty(block.Hint)) b["hint"] = block.Hint;
                if (block.Kind == ReviewBlockKind.Text) b["lines"] = block.Lines;
                if (block.Kind == ReviewBlockKind.Score || block.Kind == ReviewBlockKind.Average) b["scale"] = block.Scale;
                if (block.Disqualifying) b["disqualifying"] = true;
                if (block.Kind == ReviewBlockKind.Score && !block.WithComment) b["comment"] = false;
                if (block.Options.Count > 0) b["options"] = new List<object>(block.Options.ToArray());
                if (block.Fields.Count > 0)
                {
                    var fields = new List<object>();
                    foreach (var field in block.Fields)
                    {
                        var f = new Dictionary<string, object>();
                        f["id"] = field.Id;
                        f["label"] = field.Label ?? "";
                        if (!string.IsNullOrEmpty(field.Source)) f["source"] = field.Source;
                        fields.Add(f);
                    }
                    b["fields"] = fields;
                }
                blocks.Add(b);
            }
            node["blocks"] = blocks;
            return node;
        }

        public static ReviewSheet ReadSheet(object value)
        {
            var node = Json.AsObject(value);
            if (node == null) return null;
            var sheet = new ReviewSheet();
            var id = Json.AsString(Json.Field(node, "id"));
            if (!string.IsNullOrEmpty(id)) sheet.Id = id;
            sheet.Name = Json.AsString(Json.Field(node, "name")) ?? "Fiche de relecture";
            sheet.Description = Json.AsString(Json.Field(node, "description")) ?? "";
            var blocks = Json.AsList(Json.Field(node, "blocks"));
            if (blocks != null)
                foreach (var entry in blocks)
                {
                    var b = Json.AsObject(entry);
                    if (b == null) continue;
                    var block = new ReviewBlock();
                    var blockId = Json.AsString(Json.Field(b, "id"));
                    if (!string.IsNullOrEmpty(blockId)) block.Id = blockId;
                    var kind = Json.AsString(Json.Field(b, "kind")) ?? ReviewBlockKind.Text;
                    // Une nature qu'on ne connaît pas (un Marabook plus récent) se lit comme un texte libre : rien n'est perdu.
                    block.Kind = Array.IndexOf(ReviewBlockKind.All, kind) >= 0 ? kind : ReviewBlockKind.Text;
                    block.Title = Json.AsString(Json.Field(b, "title")) ?? "";
                    block.Hint = Json.AsString(Json.Field(b, "hint")) ?? "";
                    block.Lines = Math.Max(1, Math.Min(40, Json.AsInt(Json.Field(b, "lines"), 4)));
                    block.Scale = ReviewBlock.ClampScale(Json.AsInt(Json.Field(b, "scale"), 5));
                    block.Disqualifying = Json.AsBool(Json.Field(b, "disqualifying"), false);
                    block.WithComment = Json.AsBool(Json.Field(b, "comment"), true);
                    var options = Json.AsList(Json.Field(b, "options"));
                    if (options != null)
                        foreach (var option in options) block.Options.Add(Json.AsString(option) ?? "");
                    var fields = Json.AsList(Json.Field(b, "fields"));
                    if (fields != null)
                        foreach (var fieldEntry in fields)
                        {
                            var f = Json.AsObject(fieldEntry);
                            if (f == null) continue;
                            var field = new ReviewField();
                            var fieldId = Json.AsString(Json.Field(f, "id"));
                            if (!string.IsNullOrEmpty(fieldId)) field.Id = fieldId;
                            field.Label = Json.AsString(Json.Field(f, "label")) ?? "";
                            field.Source = Json.AsString(Json.Field(f, "source")) ?? "";
                            block.Fields.Add(field);
                        }
                    sheet.Blocks.Add(block);
                }
            return sheet;
        }

        // ------------------------------------------------------------ les réponses

        public static Dictionary<string, object> BuildAnswers(ReviewAnswers answers)
        {
            var node = new Dictionary<string, object>();
            var blocks = new Dictionary<string, object>();
            foreach (var pair in answers.Blocks)
            {
                if (pair.Value.IsEmpty) continue;
                var a = new Dictionary<string, object>();
                if (!string.IsNullOrEmpty(pair.Value.Text)) a["text"] = pair.Value.Text;
                if (pair.Value.Score > 0) a["score"] = pair.Value.Score;
                if (pair.Value.Choice >= 0) a["choice"] = pair.Value.Choice;
                if (pair.Value.Flags.Count > 0)
                {
                    var flags = new List<object>();
                    foreach (var flag in pair.Value.Flags) flags.Add((double)flag);
                    a["flags"] = flags;
                }
                blocks[pair.Key] = a;
            }
            node["blocks"] = blocks;
            if (answers.Fields.Count > 0)
            {
                var fields = new Dictionary<string, object>();
                foreach (var pair in answers.Fields) fields[pair.Key] = pair.Value ?? "";
                node["fields"] = fields;
            }
            return node;
        }

        public static ReviewAnswers ReadAnswers(object value)
        {
            var node = Json.AsObject(value);
            if (node == null) return null;
            var answers = new ReviewAnswers();
            var blocks = Json.AsObject(Json.Field(node, "blocks"));
            if (blocks != null)
                foreach (var pair in blocks)
                {
                    var a = Json.AsObject(pair.Value);
                    if (a == null) continue;
                    var answer = new ReviewAnswer
                    {
                        Text = Json.AsString(Json.Field(a, "text")) ?? "",
                        Score = Math.Max(0, Json.AsInt(Json.Field(a, "score"), 0)),
                        Choice = Json.AsInt(Json.Field(a, "choice"), -1)
                    };
                    var flags = Json.AsList(Json.Field(a, "flags"));
                    if (flags != null)
                        foreach (var flag in flags)
                        {
                            var index = Json.AsInt(flag, -1);
                            if (index >= 0 && !answer.Flags.Contains(index)) answer.Flags.Add(index);
                        }
                    answers.Blocks[pair.Key] = answer;
                }
            var fields = Json.AsObject(Json.Field(node, "fields"));
            if (fields != null)
                foreach (var pair in fields) answers.Fields[pair.Key] = Json.AsString(pair.Value) ?? "";
            return answers;
        }

        // ------------------------------------------------------------ l'envoi

        public static Dictionary<string, object> BuildSending(ReviewSending sending)
        {
            var node = new Dictionary<string, object>();
            node["id"] = sending.Id;
            node["title"] = sending.Title ?? "";
            node["date"] = sending.Date ?? "";
            if (!string.IsNullOrEmpty(sending.Deadline)) node["deadline"] = sending.Deadline;
            if (!string.IsNullOrEmpty(sending.Message)) node["message"] = sending.Message;
            if (sending.AuthorHidden) node["authorHidden"] = true;
            if (!string.IsNullOrEmpty(sending.BookId)) node["book"] = sending.BookId;
            if (sending.Closed) node["closed"] = true;
            if (sending.Readers.Count > 0) node["readers"] = new List<object>(sending.Readers.ToArray());
            var texts = new List<object>();
            foreach (var text in sending.Texts)
            {
                var t = new Dictionary<string, object>();
                t["item"] = text.ItemId;
                t["title"] = text.Title ?? "";
                t["snapshot"] = text.SnapshotId ?? "";
                t["words"] = text.Words;
                texts.Add(t);
            }
            node["texts"] = texts;
            if (sending.Sheet != null) node["sheet"] = BuildSheet(sending.Sheet);
            return node;
        }

        public static ReviewSending ReadSending(object value)
        {
            var node = Json.AsObject(value);
            if (node == null) return null;
            var sending = new ReviewSending();
            var id = Json.AsString(Json.Field(node, "id"));
            if (!string.IsNullOrEmpty(id)) sending.Id = id;
            sending.Title = Json.AsString(Json.Field(node, "title")) ?? "";
            sending.Date = Json.AsString(Json.Field(node, "date")) ?? "";
            sending.Deadline = Json.AsString(Json.Field(node, "deadline")) ?? "";
            sending.Message = Json.AsString(Json.Field(node, "message")) ?? "";
            sending.AuthorHidden = Json.AsBool(Json.Field(node, "authorHidden"), false);
            sending.BookId = Json.AsString(Json.Field(node, "book")) ?? "";
            sending.Closed = Json.AsBool(Json.Field(node, "closed"), false);
            sending.Readers = Json.AsStringList(Json.Field(node, "readers"));
            var texts = Json.AsList(Json.Field(node, "texts"));
            if (texts != null)
                foreach (var entry in texts)
                {
                    var t = Json.AsObject(entry);
                    if (t == null) continue;
                    sending.Texts.Add(new ReviewSentText
                    {
                        ItemId = Json.AsString(Json.Field(t, "item")) ?? "",
                        Title = Json.AsString(Json.Field(t, "title")) ?? "",
                        SnapshotId = Json.AsString(Json.Field(t, "snapshot")) ?? "",
                        Words = Json.AsInt(Json.Field(t, "words"), 0)
                    });
                }
            sending.Sheet = ReadSheet(Json.Field(node, "sheet"));
            return sending;
        }

        // ------------------------------------------------------------ le retour

        public static Dictionary<string, object> BuildReturn(ReviewReturn r)
        {
            var node = new Dictionary<string, object>();
            node["id"] = r.Id;
            node["sending"] = r.SendingId ?? "";
            node["reader"] = r.Reader ?? "";
            if (!string.IsNullOrEmpty(r.ReturnedAt)) node["returnedAt"] = r.ReturnedAt;
            if (!string.IsNullOrEmpty(r.ImportedAt)) node["importedAt"] = r.ImportedAt;
            if (r.Rendered) node["rendered"] = true;
            if (r.Source != ReviewReturn.SourceBeta) node["source"] = r.Source ?? "";
            if (r.Answers != null) node["answers"] = BuildAnswers(r.Answers);
            if (r.ReadItems.Count > 0) node["read"] = new List<object>(r.ReadItems.ToArray());
            var notes = new List<object>();
            foreach (var note in r.Notes)
            {
                var n = new Dictionary<string, object>();
                n["id"] = note.Id;
                n["item"] = note.ItemId ?? "";
                n["p"] = note.Paragraph;
                n["s"] = note.Start;
                if (note.EndParagraph != note.Paragraph) n["ep"] = note.EndParagraph;
                n["e"] = note.End;
                if (!string.IsNullOrEmpty(note.Quote)) n["quote"] = note.Quote;
                if (!string.IsNullOrEmpty(note.Text)) n["text"] = note.Text;
                if (!string.IsNullOrEmpty(note.Kind)) n["kind"] = note.Kind;
                if (!string.IsNullOrEmpty(note.Created)) n["created"] = note.Created;
                notes.Add(n);
            }
            node["notes"] = notes;
            return node;
        }

        public static ReviewReturn ReadReturn(object value)
        {
            var node = Json.AsObject(value);
            if (node == null) return null;
            var r = new ReviewReturn();
            var id = Json.AsString(Json.Field(node, "id"));
            if (!string.IsNullOrEmpty(id)) r.Id = id;
            r.SendingId = Json.AsString(Json.Field(node, "sending")) ?? "";
            r.Reader = Json.AsString(Json.Field(node, "reader")) ?? "";
            r.ReturnedAt = Json.AsString(Json.Field(node, "returnedAt")) ?? "";
            r.ImportedAt = Json.AsString(Json.Field(node, "importedAt")) ?? "";
            r.Rendered = Json.AsBool(Json.Field(node, "rendered"), false);
            r.Source = Json.AsString(Json.Field(node, "source")) ?? ReviewReturn.SourceBeta;
            r.Answers = ReadAnswers(Json.Field(node, "answers"));
            r.ReadItems = Json.AsStringList(Json.Field(node, "read"));
            var notes = Json.AsList(Json.Field(node, "notes"));
            if (notes != null)
                foreach (var entry in notes)
                {
                    var n = Json.AsObject(entry);
                    if (n == null) continue;
                    var note = new ReviewNote();
                    var noteId = Json.AsString(Json.Field(n, "id"));
                    if (!string.IsNullOrEmpty(noteId)) note.Id = noteId;
                    note.ItemId = Json.AsString(Json.Field(n, "item")) ?? "";
                    note.Paragraph = Json.AsInt(Json.Field(n, "p"), 0);
                    note.Start = Json.AsInt(Json.Field(n, "s"), 0);
                    note.EndParagraph = Json.AsInt(Json.Field(n, "ep"), note.Paragraph);
                    note.End = Json.AsInt(Json.Field(n, "e"), 0);
                    note.Quote = Json.AsString(Json.Field(n, "quote")) ?? "";
                    note.Text = Json.AsString(Json.Field(n, "text")) ?? "";
                    note.Kind = Json.AsString(Json.Field(n, "kind")) ?? "";
                    note.Created = Json.AsString(Json.Field(n, "created")) ?? "";
                    r.Notes.Add(note);
                }
            return r;
        }

        // ------------------------------------------------------------ le projet

        /// <summary>Vrai si le projet a quoi que ce soit à écrire.</summary>
        public static bool HasReviews(Project project)
        {
            return project.ReviewSheets.Count > 0 || project.ReviewSendings.Count > 0 || project.ReviewReturns.Count > 0;
        }

        public static Dictionary<string, object> BuildProject(Project project)
        {
            var root = new Dictionary<string, object>();
            var sheets = new List<object>();
            foreach (var sheet in project.ReviewSheets) sheets.Add(BuildSheet(sheet));
            root["sheets"] = sheets;
            var sendings = new List<object>();
            foreach (var sending in project.ReviewSendings) sendings.Add(BuildSending(sending));
            root["sendings"] = sendings;
            var returns = new List<object>();
            foreach (var r in project.ReviewReturns) returns.Add(BuildReturn(r));
            root["returns"] = returns;
            return root;
        }

        public static void ReadProject(Project project, object root)
        {
            var sheets = Json.AsList(Json.Field(root, "sheets"));
            if (sheets != null)
                foreach (var entry in sheets)
                {
                    var sheet = ReadSheet(entry);
                    if (sheet != null && project.FindReviewSheet(sheet.Id) == null) project.ReviewSheets.Add(sheet);
                }
            var sendings = Json.AsList(Json.Field(root, "sendings"));
            if (sendings != null)
                foreach (var entry in sendings)
                {
                    var sending = ReadSending(entry);
                    if (sending != null) project.ReviewSendings.Add(sending);
                }
            var returns = Json.AsList(Json.Field(root, "returns"));
            if (returns != null)
                foreach (var entry in returns)
                {
                    var r = ReadReturn(entry);
                    // Un retour sans envoi n'a nulle part où s'afficher : abandonné.
                    if (r != null && ReviewFlow.FindSending(project, r.SendingId) != null) project.ReviewReturns.Add(r);
                }
        }
    }
}
