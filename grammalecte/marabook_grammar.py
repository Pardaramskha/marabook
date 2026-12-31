#!/usr/bin/env python3
# Marabook — le pont Grammalecte (batch 29, lot B).
#
# Un processus LONG piloté par Marabook en sous-processus : l'initialisation
# de Grammalecte (~1 s) se paie UNE fois, puis chaque vérification coûte le
# temps d'analyse réel. Jamais de socket (le mode serveur est proscrit —
# voir APPROVISIONNEMENT.md) : stdin/stdout uniquement.
#
# ============================== CONTRAT DE TRAME ==============================
# Un objet JSON par ligne, dans les deux sens ; les sauts de ligne internes
# sont échappés par json.dumps — une ligne EST un message, toujours.
#
# Au démarrage, le pont annonce :
#   {"ready": true, "version": "<version Grammalecte>", "context": true}
# « context » : les règles de contexte de Marabook répondent ; sinon false, avec « contextError » (la
# raison). Une règle qui plante en cours de route ajoute « contextError » à la réponse de sa requête.
#
# Requête (Marabook → pont) :
#   {"id": <entier>, "text": "<paragraphe>", "options": {"gn": true, ...}}
#   - id      : jeton d'appariement, RENDU TEL QUEL dans la réponse — c'est
#               lui qui apparie la réponse à sa demande dans le pipeline
#               différé de Marabook.
#   - text    : le paragraphe entier (l'accord a besoin de la phrase), déjà
#               normalisé NFC par Marabook. Les offsets rendus (nStart/nEnd)
#               sont des indices de POINTS DE CODE dans CE texte — la
#               conversion vers les unités UTF-16 du pivot appartient à
#               Marabook (OffsetMapper).
#   - options : le jeu d'options COMPLET, envoyé à chaque requête (le pont
#               reste sans état — pas de set_options rémanent).
#
# Réponse (pont → Marabook) :
#   {"id": <entier>, "errors": [{"nStart": .., "nEnd": .., "sRuleId": "..",
#                                "sType": "..", "sMessage": "..",
#                                "aSuggestions": ["..", ...]}, ...]}
# En cas d'échec d'analyse d'UNE requête :
#   {"id": <entier>, "error": "<message>"}
# Les règles de contexte de Marabook (2.2.0, marabook_context.py) arrivent dans la même liste :
# sRuleId « contexte-… », sType « contexte » (ou « contexte_style » : relevé de style).
# Toute ligne inanalysable côté Marabook vaut « grammaire indisponible »,
# jamais une tentative de rattrapage.
#
# Commande de sortie propre : {"quit": true}  (sinon : fin de stdin, ou kill).
#
# ---- L'étage STYLE (batch 44) — même tube, deux requêtes de plus, servies
# par marabook_style.py (rien de nouveau n'est embarqué : le dictionnaire
# morphologique, le conjugueur et le thésaurus de Grammalecte suffisent) :
#
#   {"id": <entier>, "style": "<paragraphe>", "options": {"adverbs": true,
#                                  "dull": true, "dullVerbs": ["être", ...]}}
#   → {"id": <entier>, "findings": [{"nStart": .., "nEnd": .., "kind":
#                                    "adverb" | "dull", "word": "..",
#                                    "lemma": ".."}, ...]}
#
#   {"id": <entier>, "synonyms": "<mot tel qu'écrit>"}
#   → {"id": <entier>, "groups": [{"pos": "Verbe", "lemma": "faire",
#                                  "words": ["accomplissait", ...]}, ...]}
#     (synonymes FLÉCHIS comme le mot demandé quand le conjugueur ou les
#     tables de flexion le permettent ; vide si le mot est inconnu.)
#
# ---- LE CONJUGUEUR (20/11) :
#   {"id": <entier>, "conjugate": "<verbe ou forme conjuguée>",
#    "options": {"pronominal": false, "negative": false, "compound": false,
#                "interrogative": false, "feminine": false}}
#   → {"id": <entier>, "verb": "manger", "info": "1ᵉʳ groupe · transitif…",
#      "lemmas": ["manger"], "pronominal": 0, "usedPronominal": false,
#      "table": {"t_ipre": "Présent", "ipre1": "je mange", ...}}
#     (verb vide : le mot n'est pas un verbe connu.)
# ==============================================================================

import contextlib
import io
import json
import sys

# UTF-8 EXPLICITE des deux côtés, quelle que soit la console/codepage Windows
# (PYTHONIOENCODING est posé par Marabook en ceinture ; ceci est la bretelle).
# stdin en utf-8-SIG : le wrapper StandardInput de .NET Framework écrit le
# PRÉAMBULE de Console.InputEncoding dans le tube au moment où on y accède
# (AutoFlush=true dans son getter) — sous une console en codepage 65001, un
# BOM précède donc la première requête. utf-8-sig l'avale s'il existe et se
# comporte comme utf-8 sinon. (Attrapé par la sonde UI du batch 29 : la
# PREMIÈRE requête mourait d'un « Unexpected UTF-8 BOM ».)
sys.stdin = io.TextIOWrapper(sys.stdin.buffer, encoding="utf-8-sig")
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding="utf-8", newline="\n")

import grammalecte


def load_personal(spell, entries):
    """Le dictionnaire personnel de Marabook (1.0.3) : des triplets
    [forme, lemme, étiquette] (voir PersonalLexicon.cs), chargés comme
    dictionnaire personnel du vérificateur — Grammalecte accorde alors
    autour des mots inventés (prénoms genrés, noms, adjectifs). Une liste
    vide le retire. Un échec ne tue ni la requête ni le pont."""
    try:
        if not entries:
            spell.deactivatePersonalDictionary()
        else:
            from grammalecte.graphspell.dawg import DAWG
            sink = io.StringIO()
            # Le constructeur du DAWG écrit sa progression sur stdout : le
            # tube JSON n'en veut pas.
            with contextlib.redirect_stdout(sink):
                dawg = DAWG([tuple(entry) for entry in entries], "S", "fr", "Français", "marabook")
                obj = dawg.getBinaryAsJSON()
            if isinstance(obj, str):
                obj = json.loads(obj)
            spell.setPersonalDictionary(obj)
        spell.clearStorage()  # le cache morphologique date d'avant
    except Exception as exception:
        print("dictionnaire personnel ignoré : " + str(exception), file=sys.stderr, flush=True)


def main():
    checker = grammalecte.GrammarChecker("fr")
    engine = checker.getGCEngine()
    # Le second regard (23/09) : les faux positifs connus de Grammalecte
    # (accord par-dessus un complément, participe nominalisé après « de »)
    # sont retirés ici, avec les analyses du même dictionnaire.
    import marabook_filters
    from grammalecte.graphspell.tokenizer import Tokenizer
    spell = checker.getSpellChecker()
    tokenizer = Tokenizer("fr")
    # La grammaire en contexte se charge et s'essaie ICI (30/12) : absente ou abîmée, l'application le
    # lit dans la ligne « ready » et le montre — la sortie d'erreur, elle, n'est lue par personne.
    context = None
    context_error = None
    try:
        import marabook_context
        marabook_context.find(spell, tokenizer, "Les lampes du vieux port s'allumaient une à une.", [])
        context = marabook_context
    except Exception as exception:
        context_error = type(exception).__name__ + " : " + str(exception)
        print("grammaire en contexte ignorée : " + str(exception), file=sys.stderr, flush=True)
    ready = {"ready": True, "version": engine.version, "context": context is not None}
    if context_error:
        ready["contextError"] = context_error
    print(json.dumps(ready, ensure_ascii=False), flush=True)
    for line in sys.stdin:
        line = line.strip()
        if not line:
            continue
        request_id = None
        try:
            request = json.loads(line)
            if request.get("quit"):
                break
            request_id = request.get("id")
            if "lexicon" in request:
                load_personal(spell, request.get("lexicon"))
            if "style" in request:
                import marabook_style
                findings = marabook_style.analyze_style(
                    request.get("style") or "", request.get("options"))
                print(json.dumps({"id": request_id, "findings": findings},
                                 ensure_ascii=False), flush=True)
                continue
            if "synonyms" in request:
                import marabook_style
                groups = marabook_style.synonyms(request.get("synonyms") or "")
                print(json.dumps({"id": request_id, "groups": groups},
                                 ensure_ascii=False), flush=True)
                continue
            if "conjugate" in request:
                import marabook_style
                answer = marabook_style.conjugate(request.get("conjugate") or "",
                                                  request.get("options"))
                answer["id"] = request_id
                print(json.dumps(answer, ensure_ascii=False), flush=True)
                continue
            text = request.get("text", "")
            options = request.get("options") or None
            errors = []
            found = marabook_filters.keep(spell, tokenizer, text,
                                          list(engine.parse(text, "FR", dOptions=options)))
            # La grammaire en contexte (2.2.0, lot 8), sous garde : module absent ou abîmé, règle
            # qui plante — la grammaire d'origine répond comme avant, et la réponse le dit.
            failed = None
            if context is not None:
                try:
                    found = found + context.find(spell, tokenizer, text, found, options)
                except Exception as exception:
                    failed = type(exception).__name__ + " : " + str(exception)
            for error in found:
                errors.append({
                    "nStart": error.get("nStart"),
                    "nEnd": error.get("nEnd"),
                    "sRuleId": error.get("sRuleId", ""),
                    "sType": error.get("sType", ""),
                    "sMessage": error.get("sMessage", ""),
                    "aSuggestions": error.get("aSuggestions", []),
                })
            answer = {"id": request_id, "errors": errors}
            if failed:
                answer["contextError"] = failed
            print(json.dumps(answer, ensure_ascii=False), flush=True)
        except Exception as exception:  # le pont ne meurt pas d'UNE requête
            print(json.dumps({"id": request_id, "error": str(exception)}),
                  flush=True)


if __name__ == "__main__":
    main()
