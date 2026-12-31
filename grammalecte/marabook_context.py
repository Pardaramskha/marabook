#!/usr/bin/env python3
# Marabook — la grammaire en contexte (2.2.0, lot 8).
#
# Des accords que Grammalecte laisse passer, attrapés avec prudence. Chaque
# règle part de l'ANALYSE des mots (le dictionnaire morphologique de
# Grammalecte, déjà chargé par le pont), jamais d'un motif de lettres ; elle
# refuse de se prononcer dès qu'une lecture juste existe ; son message nomme
# le sujet qu'elle suppose ; elle ne propose jamais plus d'une correction.
#
# Les règles, et ce qu'elles ajoutent à Grammalecte (mesuré le 30/12/2026 :
# il relève déjà « Les lampes de l'estuaire s'allumait », « bien qu'il est »,
# « la grille qu'il n'avait jamais franchi », « sensé venir », « au moment
# ou ») :
#   contexte-sujet-verbe      sujet et verbe séparés par un complément que
#                             Grammalecte ne franchit pas (« du », « des »,
#                             deux compléments, un pronom devant le verbe)
#   contexte-sujet-inverse    sujet placé après le verbe (« d'où dépassait
#                             deux avirons », « Au fond brillait deux lampes »)
#   contexte-mode             « bien que », « sans que », « avant que »… suivis
#                             de l'indicatif quand un pronom sépare le sujet du
#                             verbe ; « après que » suivi du subjonctif
#   contexte-participe-que    participe avec « que » placé devant, un pronom
#                             entre le sujet et l'auxiliaire
#   contexte-attribut         adjectif ou participe attribut, loin de son nom
#   contexte-sujets-coordonnes  deux sujets reliés par « et », verbe au singulier (30/12)
#   contexte-groupe-nu        nom sans déterminant après une virgule, adjectif mal accordé (30/12)
#   contexte-futur-conditionnel    « j'aurai dû » pour « j'aurais dû »
#   contexte-subjonctif-imparfait  « bien que ce fut », « fut-ce » sans accent
#   contexte-imperatif        « Écoutes, Marthe » en tête de réplique
#   contexte-courrait         « courrait », « mourrait » dans un récit au passé
#   contexte-construction     enjoindre à, intimer à, répugner à, s'efforcer de
#   contexte-lequel           « la table sur lequel » : le pronom ne s'accorde avec aucun nom
#   contexte-pris             « un enfant prit en flagrant délit » : le participe
#   contexte-cents            « neuf-cent ans » : cent multiplié prend un s devant un nom
#                             (« la salle, longue et voûtée, était éclairé »)
#   contexte-sense-cense      « sensé » devant un infinitif
#   contexte-ou               « ou » pour « où » après un mot de lieu ou de
#                             temps ; « où » pour « ou » dans une locution
#
# Une erreur que Grammalecte signale déjà au même endroit n'est pas doublée.
# « Après que » suivi du subjonctif passe en STYLE dans un dialogue (sType
# « contexte_style ») — le parler des personnages —, y compris quand c'est
# Grammalecte qui l'a relevé.
#
# Ce module peut manquer ou être abîmé : le pont l'appelle sous garde, et la
# grammaire d'origine marche alors comme avant.

import re

_conj = None


def _conjugator():
    global _conj
    if _conj is None:
        import grammalecte.fr.conj as conj
        _conj = conj
    return _conj


# ------------------------------------------------------------ les mots

_SING = {"le": "m", "la": "f", "l": None, "un": "m", "une": "f", "ce": "m", "cet": "m", "cette": "f",
         "mon": None, "ma": "f", "ton": None, "ta": "f", "son": None, "sa": "f", "notre": None, "votre": None,
         "leur": None, "chaque": None}
_PLUR = {"les", "des", "ces", "mes", "tes", "ses", "nos", "vos", "leurs", "plusieurs", "quelques",
         "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix", "onze", "douze",
         "vingt", "trente", "cent", "mille"}
_PREPS = {"de", "d", "du", "des", "à", "au", "aux", "en", "sur", "sous", "dans", "sans", "pour", "contre",
          "vers", "chez", "par", "devant", "derrière", "près", "depuis"}
_CONTRACT_SING = {"du": "m", "au": "m"}
_CONTRACT_PLUR = {"des", "aux"}
_CLITICS = {"ne", "n", "se", "s", "me", "m", "te", "t", "le", "la", "l", "les", "lui", "leur", "y", "en", "nous", "vous"}
_SUBJECT_PRONOUNS = {"je": "1s", "j": "1s", "tu": "2s", "il": "3s", "elle": "3s", "on": "3s",
                     "nous": "1p", "vous": "2p", "ils": "3p", "elles": "3p"}
_INDEFINITE = {"personne", "nul", "chacun", "rien", "tout", "cela", "ça", "quiconque"}
# Un nom qui accepte les deux accords, ou qui n'est pas le vrai sujet.
_COLLECTIVES = {"plupart", "foule", "majorité", "minorité", "nombre", "quantité", "multitude", "dizaine", "douzaine",
                "vingtaine", "trentaine", "centaine", "millier", "milliers", "tas", "série", "groupe", "troupe",
                "poignée", "partie", "moitié", "tiers", "quart", "quarts", "reste", "ensemble", "couple", "paire",
                "bande", "file", "nuée", "masse", "totalité", "armée", "flot", "cortège", "équipe", "famille",
                "genre", "type", "sorte", "espèce", "infinité", "kyrielle", "ribambelle", "flopée", "tripotée",
                "peuple", "monde", "assemblée", "troupeau", "essaim", "horde", "meute", "rangée", "pile", "lot",
                "quinzaine", "quarantaine", "cinquantaine", "soixantaine", "huitaine", "compagnie", "volée", "nuage", "poignées", "bataillon", "régiment", "escouade", "légion", "cohorte",
                "bouquet", "collection", "suite", "succession", "chaîne", "ligne", "rang", "tribu", "clan", "race",
                "un", "une", "chacun", "chacune", "aucun", "aucune", "certains", "certaines", "beaucoup", "peu"}
_COPULAS = {"être", "sembler", "paraître", "rester", "demeurer", "devenir"}
_ADVERBS = {"très", "bien", "si", "trop", "assez", "peu", "fort", "encore", "déjà", "toujours", "jamais", "pas",
            "plus", "presque", "entièrement", "tout", "aussi", "longtemps", "souvent", "vraiment", "enfin",
            "alors", "donc", "ainsi", "seulement", "même", "point", "guère", "tant", "moins", "soudain", "vite"}
_SUBJUNCTIVE_CONJ = {("bien", "que"), ("avant", "que"), ("sans", "que"), ("pour", "que"), ("afin", "que"),
                     ("quoique",)}
_INDICATIVE = {"Ip", "Iq", "Is", "If", "K"}
_SUBJUNCTIVE = {"Sp", "Sq"}
_TENSES = ("Ip", "Iq", "Is", "If", "K", "Sp", "Sq")
# Participes qui ne s'accordent pas avec « que » : un infinitif suit ou se sous-entend, ou le
# complément dit une mesure.
_NO_AGREEMENT = {"fait", "laissé", "pu", "dû", "voulu", "fallu", "su", "cru", "pensé", "dit", "espéré", "souhaité",
                 "prévu", "permis", "osé", "désiré", "coûté", "valu", "pesé", "mesuré", "duré", "vécu", "couru",
                 "dormi", "marché", "régné", "semblé", "paru", "été", "eu"}
# Noms qu'un « que » complète sans les reprendre (« la preuve qu'il m'a vu »).
_COMPLETIVE_NOUNS = {"preuve", "fait", "idée", "impression", "sentiment", "certitude", "crainte", "peur", "espoir",
                     "nouvelle", "conviction", "pensée", "signe", "fois", "façon", "manière", "sensation", "illusion",
                     "raison", "condition", "mesure", "hypothèse", "promesse", "assurance", "rumeur", "bruit",
                     "chance", "risque", "moment", "instant", "jour", "temps", "point"}
_SAYING = {"prévenir", "avertir", "informer", "persuader", "convaincre", "assurer", "aviser", "rassurer", "dire",
           "répondre", "annoncer", "jurer", "promettre", "écrire", "rappeler", "expliquer", "apprendre"}
_OU_ANCHORS = {"là", "partout", "endroit", "moment", "instant", "époque", "cas", "mesure"}
# « le jour ou il vient » peut coordonner deux propositions : ces mots ne tranchent qu'en tête de phrase.
_OU_TIME = {"jour", "soir", "matin", "nuit", "année", "heure"}
_OU_FIXED = [("tôt", "tard"), ("plus", "moins"), ("oui", "non"), ("peu", "prou"), ("vrai", "faux"), ("pile", "face")]
_END = {".", "!", "?", "…", ";", ":"}
_OPENERS = {"—", "–", "-", "«", "“", "\"", "(", "»", "”"}
_COORD = {"et", "ou", "ni", "comme", "ainsi", "mais", "puis", "car", "donc", "or"}


class _Text:
    def __init__(self, spell, tokenizer, text):
        self.spell = spell
        self.text = text
        self.tokens = [t for t in tokenizer.genTokens(text) if t["sType"] != "SPACE"]
        self._readings = {}

    def __len__(self):
        return len(self.tokens)

    def kind(self, i):
        return self.tokens[i]["sType"] if 0 <= i < len(self.tokens) else None

    def value(self, i):
        return self.tokens[i]["sValue"] if 0 <= i < len(self.tokens) else ""

    def low(self, i):
        "le mot en minuscules, sans son apostrophe"
        return self.value(i).rstrip("'’").lower()

    def is_word(self, i):
        return self.kind(i) in ("WORD", "WORDELD")

    def is_punct(self, i, values=None):
        if self.kind(i) != "PUNC":
            return False
        return values is None or self.value(i) in values

    def readings(self, i):
        "les analyses d'un mot, chacune en (lemme, [étiquettes], drapeaux du verbe)"
        if not self.is_word(i):
            return []
        if i in self._readings:
            return self._readings[i]
        value = self.low(i) if self.kind(i) == "WORDELD" else self.value(i)
        morphs = self.spell.getMorph(value)
        if not morphs and value[:1].isupper() and (i == 0 or self.is_punct(i - 1)):
            morphs = self.spell.getMorph(value.lower())
        self._readings[i] = self._parse(morphs)
        return self._readings[i]

    def analyse(self, word):
        "les analyses d'un mot qui n'est pas un jeton du texte"
        return self._parse(self.spell.getMorph(word))

    @staticmethod
    def _parse(morphs):
        result = []
        for morph in morphs:
            pieces = morph.split("/")
            lemma = pieces[0].lstrip(">")
            # « p;É » : ce qui suit le point-virgule est une note du lexique, pas une étiquette
            tags = [p.split(";")[0] for p in (pieces[1] if len(pieces) > 1 else "").split(":") if p]
            flags = tags[0] if tags and tags[0][:1] == "V" else ""
            result.append((lemma, [t[:2] if t[:1] == "V" and len(t) > 2 else t for t in tags], flags))
        return result

    def has(self, i, tag):
        return any(tag in tags for _, tags, _ in self.readings(i))

    def capitalized(self, i):
        value = self.value(i)
        return value[:1].isupper() and value[1:2].islower()


def _is_verb_tags(tags):
    return bool(tags) and tags[0][:1] == "V"


def _finite(t, i, word=None):
    """Les lectures conjuguées d'un mot qui n'est QUE verbe conjugué (ou un auxiliaire courant) :
    [(lemme, temps, personnes, drapeaux)], sinon []. word : le verbe détaché de son pronom
    (« souviendrait » de « souviendrait-il »), lu à la place du mot."""
    readings = t.analyse(word) if word else t.readings(i)
    if not readings:
        return []
    low = word.lower() if word else t.low(i)
    auxiliary = low in ("est", "a", "as", "ont", "sont", "ai", "avons", "avez", "fut", "fût", "eut", "eût", "soit", "ait", "es", "suis")
    result = []
    for lemma, tags, flags in readings:
        if not _is_verb_tags(tags):
            if auxiliary:
                continue
            return []
        tenses = [x for x in tags if x in _TENSES]
        persons = [x for x in tags if re.fullmatch(r"[123][sp]!?", x)]
        if not tenses:
            if auxiliary:
                continue
            return []  # infinitif, participe, impératif : pas un verbe conjugué sûr
        if "E" in tags and not auxiliary:
            return []
        result.append((lemma, tenses, [p.rstrip("!") for p in persons], flags))
    if auxiliary:
        result = [r for r in result if r[0] in ("être", "avoir")]
    return result


def _persons(finite):
    return set(p for _, _, persons, _ in finite for p in persons)


def _conjugate(finite, who):
    "la forme du même verbe, au même temps, à une autre personne — ou None"
    try:
        lemma, tenses, _, _ = finite[0]
        form = _conjugator().getConj(lemma, ":" + tenses[0], ":" + who)
        return form or None
    except Exception:
        return None


def _noun(t, i, number):
    """Le mot peut-il être un nom au nombre donné ('s' ou 'p') ? Rend ses genres possibles, ou None."""
    genders = set()
    found = False
    for _, tags, _ in t.readings(i):
        if "N" not in tags:
            continue
        if number not in tags and "i" not in tags:
            continue
        found = True
        for g in ("m", "f", "e"):
            if g in tags:
                genders.add(g)
    return genders if found else None


def _adjective(t, i):
    return any("A" in tags for _, tags, _ in t.readings(i)) and not _finite(t, i)


def _group(t, i, need_det):
    """Un groupe nominal à partir de i : déterminant, adjectifs, nom, adjectifs.
    Rend (fin exclue, tête, nombre, genres, i du déterminant) ou None."""
    start = i
    number = None
    gender = None
    low = t.low(i)
    if t.is_word(i) and low in _PLUR and (low != "des" or True):
        number = "p"
        i += 1
    elif t.is_word(i) and low in _SING:
        number = "s"
        gender = _SING[low]
        i += 1
    elif need_det:
        return None
    else:
        number = "s"  # « de naufrage », « de vieille femme » : sans déterminant
        if t.is_word(i) and _noun(t, i, "p") is not None and _noun(t, i, "s") is None:
            number = "p"
    # jusqu'à deux adjectifs devant le nom
    head = None
    for _ in range(3):
        if not t.is_word(i) or not t.readings(i):
            return None
        genders = _noun(t, i, number)
        following = t.is_word(i + 1) and _noun(t, i + 1, number) is not None and t.low(i + 1) not in _PREPS
        if genders is not None and not (_adjective(t, i) and following):
            head = i
            break
        if not _adjective(t, i):
            return None
        i += 1
    if head is None:
        return None
    genders = _noun(t, head, number)
    if gender is not None:
        genders = {gender} if (gender in genders or "e" in genders or not genders) else set()
    i = head + 1
    # un adjectif après le nom, s'il n'est que cela
    if t.is_word(i) and _adjective(t, i) and not t.has(i, "N") and not t.has(i, "G") and t.low(i) not in _PREPS:
        i += 1
    return (i, head, number, genders, start)


def _complements(t, i, limit=3):
    "saute des compléments du nom (« de l'estuaire », « des pêcheurs du village ») ; rend (fin, combien)"
    count = 0
    while count < limit:
        low = t.low(i)
        if not t.is_word(i) or low not in _PREPS:
            break
        if low in _CONTRACT_PLUR or low in _CONTRACT_SING:
            # « du port », « des vagues » : la préposition porte l'article
            j = i + 1
            number = "p" if low in _CONTRACT_PLUR else "s"
            scan = j
            head = None
            for _ in range(3):
                if not t.is_word(scan) or not t.readings(scan):
                    break
                following = t.is_word(scan + 1) and _noun(t, scan + 1, number) is not None
                if _noun(t, scan, number) is not None and not (_adjective(t, scan) and following):
                    head = scan
                    break
                if not _adjective(t, scan):
                    break
                scan += 1
            if head is None:
                break
            end = head + 1
            if t.is_word(end) and _adjective(t, end) and not t.has(end, "N") and not t.has(end, "G"):
                end += 1
            i = end
        else:
            j = i + 1
            if t.is_word(j) and t.capitalized(j) and not t.readings(j):
                i = j + 1  # « de Marthe »
            else:
                group = _group(t, j, False)
                if group is None:
                    break
                i = group[0]
        count += 1
    return i, count


def _clitics(t, i):
    while t.is_word(i) and t.low(i) in _CLITICS and not (t.low(i) in ("nous", "vous") and _finite(t, i)):
        i += 1
    return i


def _sentence_starts(t):
    "les rangs où commence une phrase (après un point, ou en tête), ouvrants sautés"
    starts = []
    at = 0
    n = len(t)
    while at < n:
        while at < n and t.is_punct(at) and t.value(at) in _OPENERS:
            at += 1
        if at < n:
            starts.append(at)
        while at < n and not (t.is_punct(at) and t.value(at) in _END):
            at += 1
        at += 1
    return starts


def _span(t, i, j):
    return t.text[t.tokens[i]["nStart"]:t.tokens[j]["nEnd"]]


def _error(t, i, rule, message, suggestion=None, j=None, style=False):
    token = t.tokens[i]
    last = t.tokens[j if j is not None else i]
    return {"nStart": token["nStart"], "nEnd": last["nEnd"], "sRuleId": rule,
            "sType": "contexte_style" if style else "contexte", "sMessage": message,
            "aSuggestions": [suggestion] if suggestion else []}


def _in_dialogue(text, position):
    stripped = text.lstrip()
    if stripped[:1] in ("—", "–") or stripped[:2] == "- ":
        return True
    before = text[:position]
    return before.count("«") > before.count("»") or before.count("“") > before.count("”")


def _middle_dot_near(t, i):
    token = t.tokens[i]
    around = t.text[max(0, token["nStart"] - 1):token["nEnd"] + 2]
    return "·" in around or "•" in around


# ------------------------------------------------------------ 1. sujet et verbe

def _subject_verb(t, start, errors):
    group = _group(t, start, True)
    if group is None:
        return
    end, head, number, genders, _ = group
    if t.capitalized(head) or t.low(head) in _COLLECTIVES:
        return
    after, count = _complements(t, end)
    if count == 0:
        return
    verb = _clitics(t, after)
    finite = _finite(t, verb)
    if not finite:
        return
    persons = _persons(finite)
    wrong = (number == "p" and "3p" not in persons and "3s" in persons) or (number == "s" and "3s" not in persons and "3p" in persons)
    if not wrong:
        return
    # Rien d'autre que le groupe et ses compléments entre le déterminant et le verbe : ni virgule,
    # ni « et », ni « qui ».
    for k in range(start, verb):
        if not t.is_word(k) or t.low(k) in _COORD or t.low(k) in ("qui", "que", "qu", "dont", "où"):
            return
    # Un verbe sans complément d'objet suivi d'un groupe à son nombre : le sujet est peut-être après.
    transitive = any("t" in flags[2:6] for _, _, _, flags in finite)
    following = _group(t, verb + 1, True)
    if following is not None and following[2] == ("p" if "3p" in persons else "s") and not transitive:
        return
    who = "3p" if number == "p" else "3s"
    suggestion = _conjugate(finite, who)
    subject = _span(t, start, head)
    errors.append(_error(t, verb, "contexte-sujet-verbe",
                         "Le sujet semble être « " + subject + " » (" + ("pluriel" if number == "p" else "singulier")
                         + "), et non le complément qui le suit : le verbe s'accorde avec lui.", suggestion))


def _inverted_subject(t, verb, errors, reason):
    "à partir d'un verbe sans sujet devant lui : un groupe au pluriel le suit-il ?"
    finite = _finite(t, verb)
    if not finite:
        return
    persons = _persons(finite)
    if "3p" in persons or "3s" not in persons:
        return
    if any(lemma in ("falloir", "pleuvoir", "neiger") for lemma, _, _, _ in finite):
        return
    group = _group(t, verb + 1, True)
    if group is None or group[2] != "p":
        return
    end = group[0]
    after, _ = _complements(t, end)
    # Un autre groupe au singulier avant la fin : le vrai sujet est peut-être plus loin.
    k = after
    while k < len(t) and not t.is_punct(k):
        if t.low(k) in _SING and t.low(k) != "l":
            return
        if t.low(k) in _COORD or _finite(t, k):
            break
        k += 1
    suggestion = _conjugate(finite, "3p")
    errors.append(_error(t, verb, "contexte-sujet-inverse",
                         "Le sujet semble être « " + _span(t, verb + 1, group[1]) + " », placé après le verbe" + reason
                         + " : le verbe s'accorde avec lui.", suggestion))


def _inversions(t, starts, errors):
    for i in range(len(t)):
        if t.is_word(i) and t.low(i) == "où":
            verb = _clitics(t, i + 1)
            _inverted_subject(t, verb, errors, " (après « où »)")
    for start in starts:
        # « Au fond brillait deux lampes » : un complément de lieu en tête, puis le verbe.
        if not t.is_word(start) or t.low(start) not in _PREPS or t.low(start) in ("de", "d", "des", "du"):
            continue
        after, count = _complements(t, start, 2)
        if count == 0:
            continue
        verb = _clitics(t, after)
        _inverted_subject(t, verb, errors, " (complément en tête de phrase)")


# ------------------------------------------------------------ 1 bis. deux sujets reliés par « et »

# « Un mot et la foule se taisait », « Chaque homme et chaque femme reçoit » : pas deux sujets, ou
# un accord au singulier admis.
_NO_PAIR = {"un", "une", "chaque", "plusieurs", "quelques", "deux", "trois", "quatre", "cinq", "six", "sept",
            "huit", "neuf", "dix", "onze", "douze", "vingt", "trente", "cent", "mille"}
_PAIR_TIME = {"jour", "soir", "matin", "nuit", "année", "heure", "lendemain", "veille", "instant", "moment",
              "seconde", "minute", "semaine", "mois", "hiver", "été", "printemps", "automne", "fois"}
_INVERTED = re.compile("^(.+?)(?:-t)?-(il|elle|on|ils|elles)$", re.IGNORECASE)


def _is_name(t, i):
    "un nom propre : une capitale, et le dictionnaire ne le connaît pas autrement que comme prénom ou nom"
    if not t.is_word(i) or not t.capitalized(i) or t.kind(i) == "WORDELD":
        return False
    readings = t.readings(i)
    return not readings or any(tag[:1] == "M" for _, tags, _ in readings for tag in tags)


def _pair_member(t, i, first):
    "un sujet simple à partir de i : nom propre ou groupe à déterminant ; rend le rang qui le suit, ou None"
    if _is_name(t, i):
        return i + 1
    if not t.is_word(i) or t.low(i) in _NO_PAIR:
        return None
    group = _group(t, i, True)
    if group is None:
        return None
    end, head, _, _, _ = group
    low = t.low(head)
    if t.capitalized(head) or low in _COLLECTIVES or low in ("autre", "autres") or low in _PAIR_TIME:
        return None  # un titre (« Le Rouge et le Noir »), « l'un et l'autre », « le matin et le soir »
    if first:
        return end
    return _complements(t, end)[0]


def _coordinated(t, start, errors):
    "« La patience et le calme lui donnait du courage » : deux sujets en tête de phrase, verbe au singulier"
    first = _pair_member(t, start, True)
    if first is None or not t.is_word(first) or t.low(first) != "et":
        return
    second = _pair_member(t, first + 1, False)
    if second is None:
        return
    verb = _clitics(t, second)
    if not t.is_word(verb):
        return
    inverted = _INVERTED.match(t.value(verb))
    finite = _finite(t, verb, inverted.group(1) if inverted else None)
    if not finite:
        return
    persons = _persons(finite)
    if "3s" not in persons or "3p" in persons:
        return
    if inverted and inverted.group(2).lower() not in ("il", "elle"):
        return
    following = _group(t, verb + 1, True)
    if following is not None and following[2] == "s":
        # « Roméo et Juliette reste une grande pièce » ; « Le sel et le poivre manquait le cuisinier » :
        # un titre, ou un sujet placé après le verbe.
        transitive = any("t" in flags[2:6] for _, _, _, flags in finite)
        if not transitive or any(lemma in _COPULAS for lemma, _, _, _ in finite):
            return
    suggestion = _conjugate(finite, "3p")
    if suggestion and inverted:
        suggestion += "-" + inverted.group(2).lower() + "s"
    errors.append(_error(t, verb, "contexte-sujets-coordonnes",
                         "Deux sujets reliés par « et » (« " + _span(t, start, first - 1) + " » et « "
                         + _span(t, first + 1, second - 1) + " ») : le verbe se met au pluriel.", suggestion))


# ------------------------------------------------------------ 1 ter. le groupe sans déterminant

def _bare_group(t, errors):
    "« Il attendait, paupières fermés. » : après une virgule, un nom sans déterminant et son adjectif"
    for i in range(1, len(t) - 1):
        if not t.is_punct(i - 1, (",",)) or not t.is_word(i) or t.value(i)[:1].isupper():
            continue
        readings = t.readings(i)
        nouns = [tags for _, tags, _ in readings if "N" in tags]
        # Un nom, et rien qui puisse en faire un adjectif, un mot-outil ou un nom propre.
        if not nouns or any(not ("N" in tags or _is_verb_tags(tags)) or "A" in tags or "G" in tags for _, tags, _ in readings):
            continue
        # « avaient, par précaution, été enfermées », « la maison, du haut en bas, est placardée » : un
        # auxiliaire ; « moitié maure, moitié espagnol » : un adverbe.
        if any(lemma in ("être", "avoir") for lemma, _, _ in readings) or t.low(i) == "moitié":
            continue
        numbers = set(x for tags in nouns for x in ("s", "p", "i") if x in tags)
        genders = set(g for tags in nouns for g in ("m", "f", "e") if g in tags)
        if len(numbers) != 1 or "i" in numbers or len(genders) != 1 or "e" in genders:
            continue
        number = next(iter(numbers))
        j = i + 1
        if not t.is_word(j) or not _disagrees(t, j, genders, number):
            continue
        # Le groupe s'arrête là : une ponctuation, la fin, une préposition ou « et ».
        if j + 1 < len(t) and not t.is_punct(j + 1) and t.low(j + 1) not in _PREPS and t.low(j + 1) != "et":
            continue
        gender = next(iter(genders))
        errors.append(_error(t, j, "contexte-groupe-nu",
                             "« " + t.value(j) + " » se rapporte à « " + t.value(i) + " » ("
                             + ("féminin" if gender == "f" else "masculin") + " " + ("pluriel" if number == "p" else "singulier")
                             + ") : il s'accorde avec lui.", _agreed(t, j, genders, number)))


# ------------------------------------------------------------ 1 quater. les verbes (30/12)

_WISHED = {"dû", "pu", "voulu", "aimé", "préféré", "souhaité", "adoré", "fallu"}
_FUTURE_MARKS = {"quand", "lorsque", "lorsqu", "dès", "aussitôt", "sitôt", "fois", "après", "tant", "où", "demain",
                 "bientôt", "tard", "prochain", "prochaine", "ici", "jusqu", "avant", "jour", "moment"}
_SPOKEN_NOT = {"pas", "jamais", "plus", "rien"}
_DYING = {"envie", "faim", "soif", "ennui", "peur", "froid", "chaud", "honte", "impatience", "fatigue", "sommeil",
          "rire", "curiosité", "inquiétude", "chagrin", "jalousie"}
_SURE_IMPERATIVES = {"écoutes"}
_FUT_SUBJ = {"fut": "fût", "eut": "eût", "furent": "fussent", "eurent": "eussent"}
_CONCESSIVE = {"qui", "quoi", "quel", "quelle", "quels", "quelles", "où"}
_RR = re.compile("^((?:par|ac|se|con|dis|re|en)?(?:cour|mour))r(ait|aient|ais)$", re.IGNORECASE)
_RR_BLOCK = {"si", "s", "que", "qu", "sinon", "sans", "autrement", "où", "comme",
             "puisque", "puisqu", "car", "alors", "demain", "bientôt", "jour", "peut-être"}


def _sentence_bounds(t, i):
    "les rangs du premier et du dernier jeton de la phrase qui contient i"
    a = i
    while a > 0 and not (t.is_punct(a - 1) and t.value(a - 1) in _END):
        a -= 1
    b = i
    while b + 1 < len(t) and not (t.is_punct(b) and t.value(b) in _END):
        b += 1
    return a, b


def _future_conditional(t, errors):
    "« J'aurai dû te prévenir » : le futur antérieur pour le conditionnel passé"
    for i in range(1, len(t)):
        if t.value(i).lower() != "aurai" or t.low(i - 1) not in ("j", "je"):
            continue
        j = i + 1
        while t.is_word(j) and (t.low(j) in _ADVERBS or t.low(j) in _SPOKEN_NOT):
            j += 1
        # « J'aurai pas cherché », « j'aurai jamais cru » : la négation parlée, sans « ne », devant un
        # participe quelconque — au futur, on dirait « je n'aurai pas fini ».
        spoken = t.low(i + 1) in _SPOKEN_NOT and j > i + 1 and t.is_word(j) and t.has(j, "Q") and not _finite(t, j)
        if not t.is_word(j) or (t.low(j) not in _WISHED and not spoken):
            continue
        a, b = _sentence_bounds(t, i)
        # « Quand j'aurai dû payer », « j'aurai pu finir d'ici demain » : un vrai futur.
        if any(t.is_word(k) and t.low(k) in _FUTURE_MARKS for k in range(a, b + 1)):
            continue
        if any(t.is_word(k) and k != i and any("If" in tenses for _, tenses, _, _ in _finite(t, k)) for k in range(a, b + 1)):
            continue
        errors.append(_error(t, i, "contexte-futur-conditionnel",
                             "« J'aurai " + t.value(j) + " » est un futur (ce sera fait). Pour un regret ou un souhait, "
                             "le conditionnel : « j'aurais " + t.value(j) + " ».", "aurais"))


def _imperfect_subjunctive(t, errors):
    "« bien que ce fut », « qui que ce fut », « fut-ce pour une heure » : le subjonctif imparfait prend l'accent"
    n = len(t)
    for i in range(n):
        if not t.is_word(i):
            continue
        low = t.value(i).lower()
        if low in ("fut-ce", "eut-ce", "fut-il", "fut-elle") and low.endswith("ce"):
            a, b = _sentence_bounds(t, i)
            # « Fut-ce un rêve ? » : une question au passé simple.
            if t.value(b) == "?" or not any(t.is_punct(k, (",",)) for k in range(i + 1, b + 1)):
                continue
            fixed = ("Fût" if t.value(i)[:1].isupper() else "fût") if low[:1] == "f" else ("Eût" if t.value(i)[:1].isupper() else "eût")
            errors.append(_error(t, i, "contexte-subjonctif-imparfait",
                                 "Pour dire « même si c'était », le subjonctif imparfait : « " + fixed + "-ce ».", fixed + "-ce"))
            continue
        subject = None
        if (t.low(i), t.low(i + 1)) in _SUBJUNCTIVE_CONJ or t.low(i) in ("quoique", "quoiqu"):
            subject = i + (1 if t.low(i) in ("quoique", "quoiqu") else 2)
        elif t.low(i) in _CONCESSIVE and t.low(i + 1) in ("que", "qu"):
            subject = i + 2
        if subject is None:
            continue
        if t.low(subject) in ("ce", "c", "cela", "ça"):
            verb = subject + 1
        elif t.low(subject) in _FUT_SUBJ:
            verb = subject  # « quel que fut son âge » : le sujet suit
        else:
            verb = _subject_end(t, subject)
            if verb is None:
                continue
        if t.low(verb) in ("ne", "n"):
            verb += 1
        verb = _clitics(t, verb)
        if not t.is_word(verb) or t.value(verb).lower() not in _FUT_SUBJ:
            continue
        fixed = _FUT_SUBJ[t.value(verb).lower()]
        errors.append(_error(t, verb, "contexte-subjonctif-imparfait",
                             "Après « " + _span(t, i, subject - 1) + " », le subjonctif : « " + fixed
                             + " » (« " + t.value(verb) + " » est un passé simple).", fixed))


def _imperative(t, starts, errors):
    "« — Écoutes, Marthe » : l'impératif des verbes en -er ne prend pas de s"
    for start in starts:
        if not t.is_word(start) or not _in_dialogue(t.text, t.tokens[start]["nStart"]):
            continue
        value = t.value(start)
        if not value[:1].isupper() or not value.endswith("es") or len(value) < 5:
            continue
        readings = t.readings(start)
        if not any(tags and tags[0] == "V1" and "2s" in tags and "Ip" in tags for _, tags, _ in readings):
            continue
        if not t.is_punct(start + 1, (",", "!")):
            continue
        if any("N" in tags or "A" in tags for _, tags, _ in readings):
            # « Portes, fenêtres, tout était clos », « Gardes, saisissez-le ! » : un nom. Il faut l'apostrophe
            # d'un nom propre derrière la virgule — sauf « Écoutes, après tout… », qu'une réplique n'ouvre
            # jamais par le nom (hors énumération : « Écoutes, filatures, rien n'y fit »).
            sure = value.lower() in _SURE_IMPERATIVES and not (_noun(t, start + 2, "p") and t.is_punct(start + 3, (",",)))
            if not sure and not (t.is_punct(start + 1, (",",)) and _is_name(t, start + 2)):
                continue
        errors.append(_error(t, start, "contexte-imperatif",
                             "À l'impératif, un verbe en -er ne prend pas de « s » : « " + value[:-1] + " ».", value[:-1]))


def _double_r(t, errors):
    "« Il courrait dans la rue quand la pluie tomba » : le conditionnel pour l'imparfait"
    for i in range(len(t)):
        if not t.is_word(i):
            continue
        match = _RR.match(t.value(i))
        if not match:
            continue
        a, b = _sentence_bounds(t, i)
        if t.value(b) == "?":
            continue
        if any(t.is_word(k) and t.low(k) in _RR_BLOCK for k in range(a, b + 1)):
            continue
        others = [_finite(t, k) for k in range(a, b + 1) if k != i and t.is_word(k)]
        tenses = set(x for finite in others for _, ts, _, _ in finite for x in ts)
        # « Il mourrait d'envie, de faim, de soif » : l'état d'un personnage, même seul dans sa phrase.
        dying = match.group(1).lower() == "mour" and t.low(i + 1) in ("d", "de") and t.low(i + 2) in _DYING
        # Un récit au passé autour de lui, et aucun autre conditionnel.
        if "K" in tenses or (not dying and not ("Iq" in tenses or "Is" in tenses)):
            continue
        fixed = match.group(1) + match.group(2)
        errors.append(_error(t, i, "contexte-courrait",
                             "« " + t.value(i) + " » est un conditionnel (deux r). Dans un récit à l'imparfait : « "
                             + fixed + " ».", fixed))


def _constructions(t, errors):
    "enjoindre à quelqu'un de, intimer à quelqu'un de, répugner à, s'efforcer de"
    n = len(t)
    for i in range(n):
        if not t.is_word(i):
            continue
        lemmas = set(lemma for lemma, tags, _ in t.readings(i) if _is_verb_tags(tags))
        if not lemmas:
            continue
        if lemmas & {"enjoindre", "intimer"} and t.low(i - 1) in ("l", "le", "la", "les") and t.is_word(i - 1):
            j = i + 1
            while t.is_word(j) and t.low(j) in _ADVERBS:
                j += 1
            pronoun = "leur" if t.low(i - 1) == "les" else "lui"
            if t.value(i - 1)[:1].isupper():
                pronoun = pronoun.capitalize()
            if "intimer" in lemmas and t.low(j) == "au" and t.is_word(j + 1) and _noun(t, j + 1, "s"):
                # « Il l'intima au silence » : on intime quelque chose à quelqu'un.
                errors.append(_error(t, i - 1, "contexte-construction",
                                     "On intime quelque chose À quelqu'un : « " + pronoun + " " + t.value(i) + " le " + t.value(j + 1) + " ».",
                                     pronoun + " " + _span(t, i, j - 1) + " le", j))
            elif "enjoindre" in lemmas and t.low(j) == "à" and t.has(_clitics(t, j + 1), "Y"):
                # « Il l'enjoignit à se taire » : enjoindre à quelqu'un DE faire.
                vowel = t.value(j + 1)[:1].lower() in "aeiouyhéèêâîôû"
                errors.append(_error(t, i - 1, "contexte-construction",
                                     "On enjoint À quelqu'un DE faire quelque chose : « " + pronoun + " " + t.value(i) + " de… ».",
                                     None if vowel else pronoun + " " + _span(t, i, j - 1) + " de", j))
            elif t.low(j) in ("de", "d") and t.has(_clitics(t, j + 1), "Y"):
                pronoun = "leur" if t.low(i - 1) == "les" else "lui"
                if t.value(i - 1)[:1].isupper():
                    pronoun = pronoun.capitalize()
                verb = "enjoint" if "enjoindre" in lemmas else "intime"
                errors.append(_error(t, i - 1, "contexte-construction",
                                     "On " + verb + " À quelqu'un de faire quelque chose : « " + pronoun + " " + t.value(i) + " ».",
                                     pronoun + " " + t.value(i), i))
        elif "répugner" in lemmas and t.low(i + 1) in ("de", "d") and t.is_word(i + 2) and t.has(i + 2, "Y") \
                and t.low(i - 1) not in ("lui", "leur", "me", "m", "te", "t", "nous", "vous"):
            errors.append(_error(t, i + 1, "contexte-construction",
                                 "On répugne À faire quelque chose ; « il lui répugne de mentir » garde son « de ».",
                                 "à" if t.kind(i + 1) != "WORDELD" else None))
        elif "efforcer" in lemmas and t.low(i - 1) in ("se", "s", "me", "m", "te", "t", "nous", "vous") \
                and t.low(i + 1) == "à" and t.is_word(i + 2) and t.has(i + 2, "Y"):
            errors.append(_error(t, i + 1, "contexte-construction",
                                 "On s'efforce le plus souvent DE faire quelque chose ; « s'efforcer à » est rare et littéraire.",
                                 None if t.value(i + 2)[:1].lower() in "aeiouyhéèêâîôû" else "de"))


# ------------------------------------------------------------ 1 sexies. « pris » et « cents » (30/12)

_CAUGHT_OBJECTS = {"le", "la", "l", "les", "me", "m", "te", "t", "nous", "vous", "se", "s", "en", "y"}
_CAUGHT_SUBJECTS = {"il", "elle", "on", "ils", "elles", "je", "j", "tu", "qui", "ne", "n"}
_HUNDREDS = {"deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf"}
_NUMERALS = {"un", "une", "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix", "onze", "douze",
             "treize", "quatorze", "quinze", "seize", "vingt", "vingts", "trente", "quarante", "cinquante",
             "soixante", "cent", "cents", "mille", "et"}
_NUMBERED = {"page", "pages", "an", "année", "numéro", "article", "chapitre", "paragraphe", "vers", "ligne", "folio",
             "chambre", "cellule", "matricule", "salle", "lot"}


def _caught(t, errors):
    """« un enfant prit en flagrant délit » : le participe, non le passé simple. Le verbe a son complément,
    devant (« le garde le prit en flagrant délit ») ou derrière (« il prit en flagrant délit un voleur ») ;
    le participe suit un nom et n'en attend pas."""
    for i in range(1, len(t) - 3):
        if t.value(i).lower() != "prit" or t.low(i + 1) != "en" or t.low(i + 2) != "flagrant" \
                or t.low(i + 3) not in ("délit", "délits"):
            continue
        # « Le voleur, prit en flagrant délit, avoua » : l'incise suit son nom.
        p = i - 2 if t.is_punct(i - 1, (",",)) and i >= 2 else i - 1
        if not t.is_word(p) or t.low(p) in _CAUGHT_OBJECTS or t.low(p) in _CAUGHT_SUBJECTS:
            continue
        if not (t.has(p, "N") or t.has(p, "A") or _is_name(t, p)):
            continue
        k = i + 4
        if t.is_word(k) and t.low(k) not in ("de", "d", "et", "ou", "mais", "par", "comme", "qui", "que", "qu"):
            continue
        errors.append(_error(t, i, "contexte-pris",
                             "« Prit » est un passé simple (il prit). Après un nom, le participe : « pris en flagrant délit ».",
                             "Pris" if t.value(i)[:1].isupper() else "pris"))


def _hundreds(t, errors):
    "« neuf-cent ans », « trois cent hommes » : cent multiplié prend un s quand aucun nombre ne le suit"
    for i in range(len(t)):
        if not t.is_word(i):
            continue
        low = t.value(i).lower()
        if low.endswith("-cent") and low[:-5] in _HUNDREDS:
            head = i
        elif low == "cent" and i > 0 and t.is_word(i - 1) and t.low(i - 1) in _HUNDREDS:
            head = i - 1
        else:
            continue
        k = i + 1
        if not t.is_word(k) or t.low(k) in _NUMERALS or t.low(k).split("-")[0] in _NUMERALS:
            continue
        # « page deux cent du registre », « l'an neuf cent » : un rang, non un compte.
        if head > 0 and t.low(head - 1) in _NUMBERED:
            continue
        if not _noun(t, k, "p") or _finite(t, k) or t.low(k) in _PREPS:
            continue
        errors.append(_error(t, i, "contexte-cents",
                             "« Cent » multiplié prend un « s » quand aucun nombre ne le suit : « " + t.value(i) + "s " + t.value(k) + " ».",
                             t.value(i) + "s"))


# ------------------------------------------------------------ 1 quinquies. « lequel » et son nom (30/12)

_LEQUEL = {"lequel": ("m", "s"), "laquelle": ("f", "s"), "lesquels": ("m", "p"), "lesquelles": ("f", "p"),
           "auquel": ("m", "s"), "auxquels": ("m", "p"), "auxquelles": ("f", "p"),
           "duquel": ("m", "s"), "desquels": ("m", "p"), "desquelles": ("f", "p")}
_LEQUEL_FORMS = {("", "m", "s"): "lequel", ("", "f", "s"): "laquelle", ("", "m", "p"): "lesquels", ("", "f", "p"): "lesquelles",
                 ("au", "m", "s"): "auquel", ("au", "f", "s"): "à laquelle", ("au", "m", "p"): "auxquels", ("au", "f", "p"): "auxquelles",
                 ("du", "m", "s"): "duquel", ("du", "f", "s"): "de laquelle", ("du", "m", "p"): "desquels", ("du", "f", "p"): "desquelles"}
_STAND_INS = {"celui", "celle", "ceux", "celles", "un", "une", "uns", "unes", "autre", "autres", "chacun", "chacune",
              "plusieurs", "certains", "certaines", "quelqu", "personne", "tous", "toutes", "eux", "elles", "nous", "vous"}


def _relative(t, errors):
    """« la table sur lequel » : le pronom ne s'accorde avec AUCUN nom de la phrase avant lui. Le nom le plus
    proche ne suffit pas (« la maison de mon père, dans laquelle… ») : au moindre nom possible, rien."""
    for i in range(1, len(t)):
        if not t.is_word(i):
            continue
        low = t.value(i).lower()
        if low not in _LEQUEL:
            continue
        gender, number = _LEQUEL[low]
        a, _ = _sentence_bounds(t, i)
        if i - a < 2:
            continue  # « Lequel veux-tu ? » : une question
        if not (low[:2] in ("au", "du", "de") or (t.is_word(i - 1) and t.low(i - 1) in _PREPS)):
            continue  # sans préposition : « lequel » interrogatif ou sujet, autre affaire
        nearest = None
        possible = False
        for k in range(i - 1, a - 1, -1):
            if not t.is_word(k):
                continue
            word = t.low(k)
            readings = t.readings(k)
            # « la », « sur », « en » ont une lecture de nom (la note, le sur) : des mots-outils ici.
            if word in _STAND_INS:
                possible = True
                break
            if word in _SING or word in _PLUR or word in _PREPS or word in _CLITICS or word in _COORD or len(word) < 3:
                continue
            if not readings or any(tag[:1] == "M" for _, tags, _ in readings for tag in tags):
                possible = True  # un pronom, un mot inconnu, un nom propre : on ne sait pas
                break
            for _, tags, _ in readings:
                if "N" not in tags:
                    continue
                g_ok = gender in tags or "e" in tags or not any(g in tags for g in ("m", "f", "e"))
                n_ok = number in tags or "i" in tags or not any(x in tags for x in ("s", "p", "i"))
                if g_ok and n_ok:
                    possible = True
                elif nearest is None and not _finite(t, k) and t.low(k) not in _PREPS:
                    nearest = (k, tags)
            if possible:
                break
        if possible or nearest is None:
            continue
        k, tags = nearest
        # Le nom qui touche la préposition, Grammalecte le voit ; ici, celui qu'un adjectif, une incise ou
        # un verbe en sépare (ce qu'il a déjà signalé n'est pas doublé, voir find).
        g = "f" if "f" in tags else "m" if "m" in tags else None
        n = "p" if "p" in tags else "s" if "s" in tags else None
        if g is None or n is None:
            continue
        base = "au" if low[:2] == "au" else "du" if low[:2] in ("du", "de") else ""
        fixed = _LEQUEL_FORMS[(base, g, n)]
        errors.append(_error(t, i, "contexte-lequel",
                             "« " + t.value(i) + " » ne s'accorde avec aucun nom de la phrase ; il reprend sans doute « "
                             + t.value(k) + " » : « " + fixed + " ».", fixed))


# ------------------------------------------------------------ 2. le mode

def _subject_end(t, i):
    "passe un sujet simple à partir de i ; rend le rang qui le suit, ou None"
    low = t.low(i)
    if not t.is_word(i):
        return None
    if low in _SUBJECT_PRONOUNS or low in _INDEFINITE:
        return i + 1
    if t.capitalized(i) and not t.readings(i):
        return i + 1
    group = _group(t, i, True)
    if group is None:
        return None
    return group[0]


def _mood(t, errors):
    n = len(t)
    for i in range(n):
        if not t.is_word(i):
            continue
        low = t.low(i)
        nxt = t.low(i + 1) if t.is_word(i + 1) else ""
        conj = None
        after = None
        if (low, nxt if nxt != "qu" else "que") in _SUBJUNCTIVE_CONJ:
            # « je sais bien que », « si bien que », « aussi bien que » : « bien que » ne vaut qu'en tête
            # de proposition.
            if low == "bien" and not (i == 0 or t.is_punct(i - 1) or t.low(i - 1) in ("et", "mais", "car", "or")):
                continue
            conj, after = low + " que", i + 2
        elif low in ("quoique", "quoiqu"):
            conj, after = "quoique", i + 1
        elif low == "après" and nxt in ("que", "qu"):
            conj, after = "après que", i + 2
        if conj is None:
            continue
        subject = after
        if t.low(subject) in ("ne", "n"):
            subject += 1
        end = _subject_end(t, subject)
        if end is None:
            continue
        verb = _clitics(t, end)
        finite = _finite(t, verb)
        if not finite:
            continue
        tenses = set(x for _, ts, _, _ in finite for x in ts)
        who = sorted(_persons(finite))
        if conj == "après que":
            if tenses and tenses <= _SUBJUNCTIVE:
                dialogue = _in_dialogue(t.text, t.tokens[verb]["nStart"])
                errors.append(_error(t, verb, "contexte-mode",
                                     "« Après que » demande l'indicatif : l'action a déjà eu lieu.", None, None, dialogue))
            continue
        if tenses and tenses <= _INDICATIVE:
            suggestion = None
            try:
                lemma = finite[0][0]
                person = "3s" if "3s" in who else (who[0] if who else "3s")
                suggestion = _conjugator().getConj(lemma, ":Sp", ":" + person) or None
            except Exception:
                suggestion = None
            errors.append(_error(t, verb, "contexte-mode", "« " + conj.capitalize() + " » demande le subjonctif.", suggestion))


# ------------------------------------------------------------ 3. le participe et « que »

def _agreed(t, i, genders, number):
    "la forme du même adjectif ou participe accordée au genre et au nombre voulus, ou None"
    value = t.value(i)
    stems = {value}
    for ending in ("es", "e", "s"):
        if value.endswith(ending) and len(value) > len(ending) + 1:
            stems.add(value[:-len(ending)])
    lemmas = set(lemma for lemma, tags, _ in t.readings(i) if "A" in tags or "Q" in tags)
    gender = "f" if genders == {"f"} else "m" if genders == {"m"} else None
    if gender is None:
        return None
    for stem in sorted(stems, key=len):
        for ending in ("", "e", "s", "es", "le", "les", "ne", "nes", "se", "ses"):
            candidate = stem + ending
            if candidate == value:
                continue
            for morph in t.spell.getMorph(candidate):
                pieces = morph.split("/")
                tags = [p.split(";")[0] for p in (pieces[1] if len(pieces) > 1 else "").split(":") if p]
                if pieces[0].lstrip(">") not in lemmas or not ("A" in tags or "Q" in tags):
                    continue
                if (gender in tags or "e" in tags) and (number in tags or "i" in tags):
                    return candidate
    return None


def _disagrees(t, i, genders, number, participle=False):
    """Le mot est-il un adjectif ou un participe dont AUCUNE lecture ne s'accorde avec ce genre et
    ce nombre ? Faux au moindre doute. participle : le mot suit un auxiliaire — sa lecture de nom
    (« un envoyé ») ne compte pas."""
    readings = t.readings(i)
    if not readings or not genders or len(genders) != 1 or "e" in genders:
        return False
    gender = next(iter(genders))
    seen = False
    for _, tags, _ in readings:
        if not ("A" in tags or "Q" in tags):
            if participle and "N" in tags:
                continue
            return False  # nom, adverbe, verbe conjugué : on ne sait pas
        seen = True
        g_ok = gender in tags or "e" in tags or not any(g in tags for g in ("m", "f", "e"))
        n_ok = number in tags or "i" in tags or not any(x in tags for x in ("s", "p", "i"))
        if g_ok and n_ok:
            return False
    return seen


def _participle_que(t, errors):
    n = len(t)
    for q in range(1, n):
        if not t.is_word(q) or t.low(q) not in ("que", "qu"):
            continue
        # l'antécédent : le groupe nominal qui s'achève juste avant « que »
        found = None
        for start in range(max(0, q - 4), q):
            group = _group(t, start, True)
            if group is not None and group[0] == q:
                found = group
                break
        if found is None:
            continue
        _, head, number, genders, det = found
        if t.low(head) in _COMPLETIVE_NOUNS or t.capitalized(head):
            continue
        if det > 0 and t.is_word(det - 1):
            before = t.low(det - 1)
            # « parler de la lettre que » : après un infinitif, l'antécédent ne fait pas de doute (30/12).
            governed = before in _PREPS and t.is_word(det - 2) and t.has(det - 2, "Y")
            if (before in _PREPS or before in _COORD) and not governed:
                continue
            if any(lemma in _SAYING for lemma, _, _ in t.readings(det - 1)):
                continue
        end = _subject_end(t, q + 1)
        if end is None:
            continue
        i = end
        if t.low(i) in ("ne", "n"):
            i += 1
        clitic = i
        while t.is_word(i) and t.low(i) in ("me", "m", "te", "t", "nous", "vous", "lui", "leur") and not _finite(t, i):
            i += 1
        # Sans pronom entre les deux, Grammalecte voit presque tout ; pas « la lettre que personne n'a
        # encore ouvert » (30/12). Ce qu'il a déjà signalé n'est pas doublé (voir find).
        bare = i == clitic
        if not any(lemma == "avoir" for lemma, _, _, _ in _finite(t, i)):
            continue
        # Sans pronom, deux gardes de plus (mesurées sur des romans du domaine public) : « quatre jours
        # qu'il avait résolu de partir », « quelques instants après qu'elle eut fini » — un « que » de temps.
        if bare and (t.low(head).rstrip("s") in _PAIR_TIME or t.low(head) in ("ans", "an", "mois", "temps")
                     or t.low(q - 1) in ("après", "avant", "depuis", "dès", "pendant")):
            continue
        i += 1
        while t.is_word(i) and t.low(i) in _ADVERBS:
            i += 1
        if not t.is_word(i) or t.low(i) in _NO_AGREEMENT or not t.has(i, "Q"):
            continue
        if t.is_word(i + 1) and t.has(i + 1, "Y"):
            continue  # « qu'il m'a vu faire »
        if _middle_dot_near(t, i) or not _disagrees(t, i, genders, number, True):
            continue
        # …et l'objet placé APRÈS le participe : « que » ne l'est donc pas (« qu'elle eut fini son chant »,
        # « qu'il avait commencé de mettre »).
        if bare and t.is_word(i + 1) and (_group(t, i + 1, True) is not None
                                          or (t.low(i + 1) in ("de", "d", "à") and t.is_word(i + 2) and t.has(i + 2, "Y"))):
            continue
        errors.append(_error(t, i, "contexte-participe-que",
                             "Avec « avoir », le participe s'accorde avec « " + _span(t, det, head)
                             + " », repris par « que » et placé devant lui.", _agreed(t, i, genders, number)))


# ------------------------------------------------------------ 4. l'attribut détaché

def _attribute(t, start, errors):
    group = _group(t, start, True)
    if group is None:
        return
    end, head, number, genders, _ = group
    if t.capitalized(head) or t.low(head) in _COLLECTIVES or not genders or len(genders) != 1 or "e" in genders:
        return
    i, count = _complements(t, end)
    incise = False
    if t.is_punct(i, {","}):
        j = i + 1
        while j < len(t) and j - i <= 14 and not t.is_punct(j):
            if _finite(t, j) or t.low(j) in ("qui", "que", "qu", "dont", "où"):
                return
            j += 1
        if not t.is_punct(j, {","}) or j == i + 1:
            return
        incise = True
        i = j + 1
    if count == 0 and not incise:
        return  # nom et attribut voisins : Grammalecte le voit
    for k in range(start, i):
        if t.is_word(k) and t.low(k) in ("et", "ou", "ni") and k < end + 1 and not incise:
            return
    verb = i
    if t.low(verb) in ("ne", "n"):
        verb += 1
    finite = _finite(t, verb)
    if not finite or not any(lemma in _COPULAS for lemma, _, _, _ in finite):
        return
    persons = _persons(finite)
    if (number == "p" and "3p" not in persons) or (number == "s" and "3s" not in persons):
        return  # le verbe ne suit pas ce nom : ce n'est pas son sujet
    a = verb + 1
    while t.is_word(a) and t.low(a) in _ADVERBS:
        a += 1
    if not t.is_word(a) or _middle_dot_near(t, a):
        return
    if t.is_word(a + 1) and _noun(t, a + 1, "s") is not None and not t.has(a + 1, "G"):
        return  # « était grand temps » : l'adjectif va au nom qui suit
    # Après le verbe d'état, un mot qui est aussi un nom (« désert ») se juge sur sa lecture d'adjectif.
    if not _disagrees(t, a, genders, number, True):
        return
    errors.append(_error(t, a, "contexte-attribut",
                         "Cet attribut semble se rapporter à « " + _span(t, start, head) + " » ("
                         + ("féminin" if genders == {"f"} else "masculin") + " " + ("pluriel" if number == "p" else "singulier")
                         + "), dont il est séparé.", _agreed(t, a, genders, number)))


# ------------------------------------------------------------ 5. sensé, censé ; ou, où

def _sense(t, errors):
    for i in range(len(t)):
        if not t.is_word(i) or t.low(i) not in ("sensé", "sensée", "sensés", "sensées"):
            continue
        j = i + 1
        skipped = 0
        while t.is_word(j) and (t.low(j) in _CLITICS or t.low(j) in ("pas", "plus", "jamais", "rien")):
            j += 1
            skipped += 1
        if skipped == 0:
            continue  # « sensé venir » : Grammalecte le voit
        if not t.is_word(j) or not t.has(j, "Y"):
            continue
        value = t.value(i)
        errors.append(_error(t, i, "contexte-sense-cense",
                             "« Censé » (supposé) devant un infinitif ; « sensé » veut dire raisonnable.",
                             ("C" if value[0] == "S" else "c") + value[1:]))


def _ou(t, starts, errors):
    n = len(t)
    for i in range(1, n):
        if not t.is_word(i):
            continue
        low = t.low(i)
        time_start = low == "ou" and t.low(i - 1) in _OU_TIME and i >= 2 and (i - 2) in starts
        if low == "ou" and t.is_word(i - 1) and (t.low(i - 1) in _OU_ANCHORS or time_start):
            # « le jour ou elle partit » : un sujet et son verbe suivent
            j = i + 1
            if t.low(j) == "l" and t.low(j + 1) == "on":
                j += 1
            if not t.is_word(j) or t.low(j) not in _SUBJECT_PRONOUNS:
                continue
            verb = _clitics(t, j + 1)
            if not _finite(t, verb):
                continue
            anchor = t.low(i - 1)
            if anchor not in ("là", "partout") and not (i >= 2 and t.is_word(i - 2) and t.low(i - 2) in ("le", "l", "au", "du", "un", "une", "la", "cette", "ce", "cet", "à")):
                continue
            if i >= 2 and t.low(i - 2) in ("un", "une") and t.low(j) == "l":
                continue  # « un jour ou l'autre »
            errors.append(_error(t, i, "contexte-ou", "« Où », avec un accent, pour le lieu et le temps : « "
                                 + t.value(i - 1) + " où… ».", "où"))
        elif low == "où" and t.is_word(i - 1) and t.is_word(i + 1):
            pair = (t.low(i - 1), t.low(i + 1))
            if pair in _OU_FIXED:
                errors.append(_error(t, i, "contexte-ou", "« Ou », sans accent, entre deux termes : « "
                                     + pair[0] + " ou " + pair[1] + " ».", "ou"))


# ------------------------------------------------------------ l'entrée

RULES = ("contexte-sujet-verbe", "contexte-sujets-coordonnes", "contexte-sujet-inverse", "contexte-mode",
         "contexte-participe-que", "contexte-attribut", "contexte-groupe-nu", "contexte-sense-cense", "contexte-ou",
         "contexte-futur-conditionnel", "contexte-subjonctif-imparfait", "contexte-imperatif", "contexte-courrait",
         "contexte-construction", "contexte-lequel", "contexte-pris", "contexte-cents")

# L'option de Grammalecte dont chaque règle dépend : éteinte par l'auteur, la règle se tait aussi.
_OPTION = {"contexte-sujet-verbe": "conj", "contexte-sujet-inverse": "conj", "contexte-mode": "vmode",
           "contexte-participe-que": "ppas", "contexte-attribut": "ppas", "contexte-sense-cense": "conf",
           "contexte-ou": "conf", "contexte-sujets-coordonnes": "conj", "contexte-groupe-nu": "gn",
           "contexte-futur-conditionnel": "conj", "contexte-subjonctif-imparfait": "vmode", "contexte-imperatif": "imp",
           "contexte-courrait": "conj", "contexte-construction": "conf", "contexte-lequel": "gn",
           "contexte-pris": "ppas", "contexte-cents": "gn"}


def find(spell, tokenizer, text, existing, options=None):
    """Les erreurs de contexte d'un paragraphe, moins celles que Grammalecte a déjà signalées au
    même endroit. existing : ses erreurs (retouchées en place pour « après que » en dialogue).
    options : le jeu d'options de Grammalecte de la requête."""
    for error in existing:
        rule = error.get("sRuleId", "") or ""
        # « y'a », « y'en a » dans une réplique : le parler d'un personnage (30/12).
        if "tu_y_attaché" in rule and _in_dialogue(text, error.get("nStart") or 0) \
                and text[error.get("nStart") or 0:][:1] in "yY":
            error["sType"] = "contexte_style"
        if "vmode_après" in rule and _in_dialogue(text, error.get("nStart") or 0):
            error["sType"] = "contexte_style"
    if len(text) < 8:
        return []
    t = _Text(spell, tokenizer, text)
    starts = _sentence_starts(t)
    errors = []
    for start in starts:
        _subject_verb(t, start, errors)
        _coordinated(t, start, errors)
        _attribute(t, start, errors)
    _inversions(t, starts, errors)
    _mood(t, errors)
    _participle_que(t, errors)
    _bare_group(t, errors)
    _future_conditional(t, errors)
    _imperfect_subjunctive(t, errors)
    _imperative(t, starts, errors)
    _double_r(t, errors)
    _constructions(t, errors)
    _relative(t, errors)
    _caught(t, errors)
    _hundreds(t, errors)
    _sense(t, errors)
    _ou(t, set(starts), errors)
    kept = []
    taken = [(e.get("nStart"), e.get("nEnd")) for e in existing if (e.get("sRuleId") or "").startswith("g")]
    for error in errors:
        if options and not options.get(_OPTION[error["sRuleId"]], True):
            continue
        if any(s is not None and error["nStart"] < e and s < error["nEnd"] for s, e in taken):
            continue
        taken.append((error["nStart"], error["nEnd"]))
        kept.append(error)
    return kept


# ------------------------------------------------------------ calibrage

# Vingt phrases JUSTES par règle, écrites avant elle : aucune ne doit être relevée.
RIGHT = {
    "contexte-sujet-verbe": [
        "Les lampes du vieux port s'allumaient une à une.",
        "Le bruit des vagues couvrait sa voix.",
        "La plupart des lampes s'allumaient.",
        "Une foule de gens attendait.",
        "Une foule de gens attendaient.",
        "Le reste des hommes dormaient.",
        "Ce genre de choses arrivent.",
        "Les trois quarts de la ville dormait.",
        "Le chien et les chats du voisin dormaient.",
        "Les chats et le chien du voisin dormaient.",
        "Le père des enfants, comme ses frères, travaillaient dur.",
        "Les soirs d'été, la ville dormait.",
        "Les jours de pluie il restait chez lui.",
        "Le soir des noces arrivèrent les invités.",
        "Les Misérables de Victor Hugo reste un grand roman.",
        "Les enfants du boulanger ne dormaient pas.",
        "La voix des marins montait du quai.",
        "Le gardien des phares attendait la relève.",
        "Les barques des pêcheurs du village rentraient au port.",
        "Une compagnie d'oiseaux tourbillonnaient dans le ciel.",
        "Le marchand de légumes porte ses cageots.",
        "Les hommes de la côte ont toujours craint la mer.",
    ],
    "contexte-sujets-coordonnes": [
        "Marthe et Odalric s'en souviendraient-ils ?",
        "Marthe et Odalric dormaient.",
        "La patience et le calme lui donnaient du courage.",
        "Le Rouge et le Noir reste un grand roman.",
        "Roméo et Juliette reste une grande pièce.",
        "L'un et l'autre se disait.",
        "Chaque homme et chaque femme recevait une part.",
        "Un mot et la foule se taisait.",
        "Deux pas et la porte s'ouvrait.",
        "Le matin et le soir il priait.",
        "Le matin et le soir priait le vieux moine.",
        "Marthe et Odalric, venez ici.",
        "Le pain et le vin, c'était tout.",
        "Entre Marthe et Odalric régnait un long silence.",
        "Le maire et le curé du village attendaient.",
        "Marthe et le chien du voisin dormaient.",
        "La mère et la fille se ressemblaient.",
        "Le vent et la pluie ne cessaient pas.",
        "Mon frère et moi partions à l'aube.",
        "Le chien de Marthe et celui d'Odalric dormait mal.",
        "Marthe ou Odalric viendrait.",
        "Ni Marthe ni Odalric ne viendrait.",
    ],
    "contexte-groupe-nu": [
        "Il attendait, paupières fermées.",
        "Il avançait, mains tendues vers elle.",
        "Elle entra, sourire aux lèvres.",
        "Marthe, furieuse, sortit.",
        "Il reprit, sourcils froncés, yeux mi-clos.",
        "Elle marchait, pieds nus.",
        "Il sortit, cheveux marron.",
        "Il recula, porte fermée.",
        "Il a vu, chose étrange, deux lampes.",
        "Elle resta là, bouche bée.",
        "Il acheta du pain, pommes mûres et vin.",
        "Les hommes, soldats aguerris, avançaient.",
        "Il dit, yeux brillants de fièvre, qu'il partait.",
        "Elle attendait, bras croisés.",
        "Il tomba, face contre terre.",
        "Elle revint, fleurs coupées à la main.",
        "Il dormait, bouche ouverte.",
        "Ils rentrèrent, soirée terminée.",
        "Elle lisait, lunettes posées sur le nez.",
        "Il courait, gens pressés autour de lui.",
        "Les fusées avaient, par précaution, été enfermées dans la cave.",
        "La maison, du haut en bas, est placardée d'affiches.",
        "Un village bizarre, moitié maure, moitié espagnol.",
    ],
    "contexte-futur-conditionnel": [
        "Je n'aurai pas fini avant la nuit.",
        "Je n'aurai jamais assez de temps.",
        "J'aurai pas fini avant demain.",
        "Quand j'aurai plus rien à dire, je partirai.",
        "J'aurai bientôt terminé.",
        "J'aurai pas le temps.",
        "J'aurai jamais la force de le faire.",
        "J'aurai plus peur, un jour.",
        "J'aurais dû te prévenir.",
        "Quand j'aurai dû payer, je te le dirai.",
        "Dès que j'aurai pu sortir, je viendrai.",
        "Une fois que j'aurai voulu partir, il sera trop tard.",
        "J'aurai fini demain.",
        "J'aurai pu finir d'ici demain.",
        "Lorsque j'aurai dû choisir, tu le sauras.",
        "J'aurai bientôt dû tout vendre.",
        "J'aurais préféré rester.",
        "J'aurais aimé le voir.",
        "J'aurai tout vu dans cette maison.",
        "Tu auras dû attendre, et je serai parti.",
        "Il aura dû partir tôt.",
        "J'aurai dû attendre trois heures quand tu arriveras.",
        "Après que j'aurai pu lui parler, nous verrons.",
        "J'aurai mon dû avant ce soir.",
        "J'aurais pu venir plus tôt.",
        "Je l'aurai voulu, au moins.",
        "Tant que j'aurai dû me taire, rien ne changera.",
        "J'aurai payé ce que je dois.",
    ],
    "contexte-subjonctif-imparfait": [
        "Bien que ce fût difficile, il partit.",
        "Qui que ce fût, il mentait.",
        "Fût-ce pour une heure, il viendrait.",
        "Fut-ce un rêve ?",
        "Ce fut un long hiver.",
        "Il fut surpris de la voir.",
        "Bien qu'il fût tard, il sortit.",
        "Quel que fût son âge, il marchait vite.",
        "Quoi que ce fût, il n'en dit rien.",
        "Avant qu'il eût fini, elle sortit.",
        "Il eut peur et recula.",
        "Sans qu'il fût besoin de parler, elle comprit.",
        "Fut-ce lui qui parla le premier ?",
        "Elle fut la première à rire.",
        "Quoiqu'il fût malade, il vint.",
        "Où que ce fût, il la suivrait.",
        "Quand ce fut fini, il sortit.",
        "Dès qu'il eut fini, il sortit.",
        "Parce que ce fut long, il s'endormit.",
        "Lorsqu'il eut parlé, tous se turent.",
    ],
    "contexte-imperatif": [
        "— Écoute, après tout, ce n'est pas si grave.",
        "— Écoutes, filatures, rien n'y faisait.",
        "Écoutes, après tout, n'est pas un mot rare.",
        "— Tu écoutes, au moins ?",
        "— Écoute, Marthe, je pars.",
        "— Tu écoutes, Marthe ?",
        "— Portes, fenêtres, tout était clos.",
        "— Parles-en à ta mère.",
        "— Penses-y demain.",
        "— Gardes, saisissez-le !",
        "— Regarde, Odalric !",
        "Écoutes, rumeurs, on ne savait plus rien.",
        "— Tu regardes, Odalric, et tu ne dis rien.",
        "— Marthe, écoute !",
        "— Viens, Marthe.",
        "— Finis, Odalric, et sors.",
        "— Attends, Marthe, je viens.",
        "— Notes prises, Odalric sortit.",
        "— Entre, Marthe, entre donc.",
        "— Tu parles, Odalric, mais tu ne fais rien.",
        "— Courage, Marthe.",
        "— Promesses, promesses, soupira-t-il.",
        "— Vas-y, Marthe !",
        "— Laisse, Odalric, je m'en charge.",
    ],
    "contexte-courrait": [
        "Il mourait d'envie de la revoir.",
        "Sans elle, il mourrait de faim.",
        "Si la pluie ne venait pas, le bétail mourrait de soif.",
        "Il mourrait de faim, pensait-elle, s'il restait là.",
        "Il savait qu'il mourrait de froid avant l'aube.",
        "Mourrait-il de faim ?",
        "Il savait qu'il mourrait bientôt.",
        "S'il tombait, il mourrait.",
        "Il courait dans la rue quand la pluie tomba.",
        "Elle mourait de faim et tremblait.",
        "Il courrait plus vite s'il le voulait.",
        "Sans elle, il mourrait de faim, pensait-il.",
        "Elle jura qu'elle courrait jusqu'au port.",
        "Il mourrait un jour, comme tout le monde.",
        "Quand il serait grand, il courrait le monde.",
        "Sinon il mourrait, c'était certain.",
        "Il se demandait où il courrait.",
        "Elle le suivrait, elle courrait s'il le fallait.",
        "Il parcourait la lande et chantait.",
        "Il accourait dès qu'on l'appelait.",
        "Pourquoi mourrait-il ?",
        "Il pensait : je courrais plus vite.",
        "Il courrait et elle le suivrait.",
        "Elle disait que le chien mourrait.",
        "Peut-être mourrait-il avant l'aube, il le craignait.",
        "Il secourait les blessés et pleurait.",
    ],
    "contexte-construction": [
        "Il lui intima le silence.",
        "Elle leur intima le calme d'un geste.",
        "Il lui enjoignit de se taire.",
        "Il l'invita au silence.",
        "Il la réduisit au silence.",
        "Il l'incita à se taire.",
        "Elle l'obligea à partir.",
        "Il lui enjoignit de se taire.",
        "Il leur enjoignit de sortir.",
        "Il lui intima de se taire.",
        "Il lui intima l'ordre de sortir.",
        "Il répugnait à mentir.",
        "Il lui répugnait de mentir.",
        "Elle s'efforçait de sourire.",
        "Il enjoignit à Marthe de partir.",
        "Il l'intimida de sa voix forte.",
        "Il la joignit de bonne heure.",
        "Il les rejoignit de nuit.",
        "Cela nous répugnait de le voir ainsi.",
        "Il s'efforça de rester calme.",
        "Elle l'enjoignit du regard.",
        "Il les força à partir.",
        "Il l'obligea de sa seule présence.",
        "Elle s'efforçait à cet exercice chaque matin.",
        "Il le pria de sortir.",
        "Il la supplia de rester.",
        "Il lui ordonna de se taire.",
    ],
    "contexte-pris": [
        "Le garde le prit en flagrant délit.",
        "Il prit en flagrant délit un voleur de pommes.",
        "On le prit en flagrant délit de vol.",
        "Marthe les prit en flagrant délit, et n'en dit rien.",
        "Un enfant pris en flagrant délit rougit toujours.",
        "Il avait l'air d'un enfant pris en flagrant délit.",
        "Elle l'avait pris en flagrant délit.",
        "Le voleur, pris en flagrant délit, avoua.",
        "Celui qui prit en flagrant délit le voleur fut récompensé.",
        "Il prit en flagrant délit son propre fils.",
        "Odalric la prit en flagrant délit de mensonge.",
        "Le garde prit en flagrant délit deux gamins.",
        "Qui les prit en flagrant délit ?",
        "Elle se prit en flagrant délit de rêverie.",
        "Il prit la fuite.",
        "L'enfant prit peur.",
        "Le chat prit son temps.",
        "Il fut pris en flagrant délit.",
        "Ils furent pris en flagrant délit de fraude.",
        "On m'a pris en flagrant délit.",
    ],
    "contexte-cents": [
        "Il avait neuf cents ans.",
        "Il avait neuf-cents ans.",
        "Trois cents hommes attendaient.",
        "Il en compta deux cent trois.",
        "Deux cent vingt soldats restaient.",
        "Trois cent mille hommes marchaient.",
        "Il ouvrit le livre à la page deux cent.",
        "En l'an neuf cent, la ville brûla.",
        "Il paya cent francs.",
        "Cent hommes suffiraient.",
        "Il en restait trois cent cinquante.",
        "Elle avait cent ans.",
        "Quatre cent quatre-vingts pas plus loin, il s'arrêta.",
        "Il en vint deux cents.",
        "Cinq cents mètres les séparaient.",
        "Deux cent un jours passèrent.",
        "Il comptait jusqu'à cent.",
        "Six cents ans plus tôt, rien n'existait.",
        "La chambre deux cent donnait sur la cour.",
        "Huit cent douze hommes tombèrent.",
    ],
    "contexte-lequel": [
        "La table sur laquelle il écrivait était bancale.",
        "La maison de mon père, dans laquelle j'ai grandi, est vendue.",
        "Le fils de la voisine, avec lequel il jouait, partit.",
        "Lequel veux-tu ?",
        "Les amis sur lesquels il comptait vinrent.",
        "Les lettres auxquelles il répondit étaient brèves.",
        "Le port auquel il pensait était loin.",
        "La rive du fleuve, le long duquel il marchait, brillait.",
        "Il ne savait pas laquelle choisir.",
        "Les raisons pour lesquelles il partit restent obscures.",
        "Marthe, sans laquelle rien n'était possible, sourit.",
        "Ceux avec lesquels il vivait se taisaient.",
        "La chambre et le salon, entre lesquels il hésitait, étaient clairs.",
        "Une de celles auxquelles il tenait.",
        "Les mains de l'homme, dans lesquelles brillait une clé, tremblaient.",
        "Le toit de la grange sous lequel ils dormaient fuyait.",
        "Il vit deux portes, dont l'une par laquelle il était entré.",
        "Les gens du village parmi lesquels il vivait l'aimaient.",
        "La ville près de laquelle il campait dormait.",
        "C'est la raison pour laquelle il vint.",
    ],
    "contexte-sujet-inverse": [
        "Il vit la barque d'où dépassaient deux avirons.",
        "C'était la maison où vivaient deux vieillards.",
        "C'était la maison où il gardait ses livres.",
        "La pièce où dormait l'enfant donnait sur la cour.",
        "Au fond brillaient deux lampes.",
        "Dans la cour jouaient des enfants.",
        "Sur la table traînait une lettre.",
        "Sur la table pose deux verres, dit-elle.",
        "Dans la cour, range les vélos.",
        "Où allait-il avec ces paquets ?",
        "Où mettait-on les clés ?",
        "Le village où il passait ses étés avait changé.",
        "L'endroit où dormait ces nuits-là le vieux gardien était froid.",
        "Au loin passait un train.",
        "Dans le port entrait une barque.",
        "Sur le quai attendaient plusieurs marins.",
        "Là où finissent les dunes commence la lande.",
        "De la cave montait une odeur de moisi.",
        "Il savait où trouver ces livres.",
        "À la fenêtre pendaient deux rideaux.",
    ],
    "contexte-mode": [
        "Bien qu'il soit tard, il sortit.",
        "Bien qu'elle le sache, elle se tait.",
        "Avant que le jour se lève, il partit.",
        "Avant qu'il ne le voie, elle sortit.",
        "Sans que personne le voie, il sortit.",
        "Sans qu'elle le sache, il la suivait.",
        "Pour qu'il lui dise la vérité, elle insista.",
        "Afin que tout le monde le sache, il le cria.",
        "Quoiqu'il en soit, elle resta.",
        "Après qu'il fut parti, elle pleura.",
        "Après qu'elle lui eut parlé, il se tut.",
        "Après que la pluie a cessé, ils sortent.",
        "Bien que fatigué, il continua.",
        "Sans que rien ne bouge, la nuit passa.",
        "Avant que Marthe ne le lui dise, il savait.",
        "Il partit bien avant que le soleil se couche.",
        "Je sais bien qu'il le voit.",
        "Il travaille si bien qu'on le remarque.",
        "Vous voyez bien que personne ne le croit.",
        "Bien qu'il lui parle peu, elle l'écoute.",
        "Sans que cela le gêne, il resta.",
        "Après qu'ils se furent tus, elle parla.",
        "Pour que nous le sachions, il écrivit.",
    ],
    "contexte-participe-que": [
        "Il fallait parler de la lettre que personne n'a encore ouverte.",
        "Quelques instants après qu'elle eut fini son chant, il sortit.",
        "Depuis huit jours qu'il avait résolu de partir, il ne dormait plus.",
        "Les années que Marthe avait vécu là comptaient double.",
        "La lettre que tu m'as envoyée est arrivée.",
        "Les fleurs que Marthe nous a données sont fanées.",
        "La preuve qu'il m'a vu est là.",
        "La peur qu'il lui a faite était grande.",
        "L'histoire qu'il m'a fait croire était fausse.",
        "Les efforts qu'il nous a fallu étaient immenses.",
        "La somme que cela m'a coûté est énorme.",
        "Il prévint la reine qu'il lui avait écrit.",
        "Il dit à la femme qu'il lui avait pardonné.",
        "Le livre qu'il m'a prêté est long.",
        "La maison qu'il nous a laissé voir était vide.",
        "Les heures qu'il m'a volées ne reviendront pas.",
        "Le fils de la femme qu'il nous a présenté riait.",
        "La chance qu'il m'a donné tort est mince.",
        "La lettre qu'il lui a écrite est longue.",
        "Les clés qu'elle m'a rendues étaient rouillées.",
        "Le jour qu'il m'a parlé, il pleuvait.",
        "La chambre que vous nous avez montrée est claire.",
        "L'idée qu'il nous a menti me blesse.",
        "Les années qu'il lui a fallu pour revenir ont passé.",
    ],
    "contexte-attribut": [
        "La salle, longue et voûtée, était éclairée.",
        "La salle du château était éclairée.",
        "Les murs de la chambre étaient peints en bleu.",
        "La porte, au fond du couloir, restait fermée.",
        "La plupart des salles étaient éclairées.",
        "Le chef des troupes était fatigué.",
        "La mer du Nord était grise.",
        "Le bruit des vagues était assourdissant.",
        "La femme du boulanger était grand temps de partir, pensa-t-il.",
        "Le fils de la voisine était parti.",
        "Les lettres de son père étaient restées là.",
        "La lumière du matin semblait pâle.",
        "Le toit de la maison paraissait neuf.",
        "La fille du pêcheur devint institutrice.",
        "Les eaux de la rivière étaient hautes.",
        "La cour, pavée de galets, était vide.",
        "Le quai, désert à cette heure, semblait immense.",
        "Les barques, tirées sur le sable, étaient sèches.",
        "L'ombre des arbres était fraîche.",
        "La voix du vieil homme était lasse.",
    ],
    "contexte-sense-cense": [
        "Il était censé venir.",
        "Elle est censée le savoir.",
        "Ils sont censés ne rien dire.",
        "C'est un homme sensé.",
        "Elle donna une réponse très sensée.",
        "Rien de sensé ne sortit de là.",
        "Un garçon sensé ne le ferait pas.",
        "Elle n'est pas censée y aller.",
        "Des gens sensés en auraient ri.",
        "Il parla en homme sensé, le regard clair.",
        "Nul n'est censé ignorer la loi.",
        "Sa conduite, peu sensée, le perdit.",
        "Elle se montra sensée et le dit.",
        "Vous étiez censés vous taire.",
        "Une décision sensée, la seule.",
        "Il est sensé, lui.",
        "Elle était censée lui écrire.",
        "On le disait sensé ; on se trompait.",
        "Ils étaient censés en parler.",
        "Rester serait plus sensé.",
    ],
    "contexte-ou": [
        "Le jour où elle partit, il pleuvait.",
        "Là où il allait, on le suivait.",
        "Un jour ou l'autre, il reviendra.",
        "Il viendra tôt ou tard.",
        "C'est plus ou moins vrai.",
        "Il vient le jour ou il vient la nuit.",
        "Au moment où il entra, tout se tut.",
        "Elle prend le train ou elle marche.",
        "Il lit le soir ou il dort.",
        "Du thé ou du café ?",
        "Partout où il passe, on le reconnaît.",
        "À l'heure où blanchit la campagne, il partit.",
        "Il travaille la nuit ou il dort, selon les semaines.",
        "Au cas où il viendrait, préviens-moi.",
        "Oui ou non ?",
        "C'est le matin ou le soir ?",
        "Dans la mesure où il le peut, il aide.",
        "Vient-il ce soir ou demain ?",
        "L'endroit où ils vivaient a brûlé.",
        "Il reste là ou il part, peu importe.",
    ],
}

# Les phrases FAUTIVES, et le mot que la règle doit relever.
WRONG = {
    "contexte-sujet-verbe": [
        ("Les lampes du vieux port s'allumait une à une.", "allumait"),
        ("Les barques des pêcheurs du village rentrait au port.", "rentrait"),
        ("Le bruit des vagues couvraient sa voix.", "couvraient"),
        ("La voix des marins montaient du quai.", "montaient"),
        ("Le gardien des phares attendaient la relève.", "attendaient"),
        ("Ces histoires de naufrage lui plaisait.", "plaisait"),
        ("Les enfants du boulanger ne dormait pas.", "dormait"),
        ("Les hommes de la côte a toujours craint la mer.", "a"),
    ],
    "contexte-sujet-inverse": [
        ("Il vit la barque d'où dépassait deux avirons.", "dépassait"),
        ("C'était la maison où vivait deux vieillards.", "vivait"),
        ("Au fond brillait deux lampes.", "brillait"),
        ("Dans la cour jouait des enfants.", "jouait"),
        ("Sur la table traînait quelques lettres.", "traînait"),
    ],
    "contexte-mode": [
        ("Sans que personne le voit, il sortit.", "voit"),
        ("Sans que nul le voit, il sortit.", "voit"),
        ("Bien que chacun le sait, nul ne parle.", "sait"),
        ("Sans que rien ne peut l'arrêter, il avança.", "peut"),
    ],
    "contexte-participe-que": [
        ("La lettre que personne n'a encore ouvert attendait.", "ouvert"),
        ("Il fallait parler de la lettre que personne n'a encore ouvert.", "ouvert"),
        ("La lettre que tu m'as envoyé est arrivée.", "envoyé"),
        ("Les clés qu'elle m'a rendu étaient rouillées.", "rendu"),
        ("La chambre que vous nous avez montré est claire.", "montré"),
    ],
    "contexte-attribut": [
        ("La salle, longue et voûtée, était éclairé.", "éclairé"),
        ("La salle du château était éclairé.", "éclairé"),
        ("La cour, pavée de galets, était désert.", "désert"),
        ("La voix du vieil homme était las.", "las"),
    ],
    "contexte-sujets-coordonnes": [
        ("Marthe et Odalric s'en souviendrait-il ?", "souviendrait-il"),
        ("La patience et le calme lui donnait du courage.", "donnait"),
        ("Marthe et le chien du voisin dormait.", "dormait"),
        ("Odalric et sa sœur partait à l'aube.", "partait"),
    ],
    "contexte-groupe-nu": [
        ("Il attendait, paupières fermés.", "fermés"),
        ("Elle avançait, mains tendus vers lui.", "tendus"),
        ("Il dormait, bouche ouvert.", "ouvert"),
        ("Elle lisait, lunettes posé sur le nez.", "posé"),
    ],
    "contexte-futur-conditionnel": [
        ("— J'aurai pas cherché plus loin, à ta place.", "aurai"),
        ("— J'aurai jamais cru ça de lui.", "aurai"),
        ("J'aurai rien dit, moi.", "aurai"),
        ("J'aurai dû te prévenir.", "aurai"),
        ("J'aurai pu t'aider, pourtant.", "aurai"),
        ("Oui, j'aurai dû le savoir.", "aurai"),
    ],
    "contexte-subjonctif-imparfait": [
        ("Bien que ce fut difficile, il partit.", "fut"),
        ("Qui que ce fut, il mentait.", "fut"),
        ("Fut-ce pour une heure, il viendrait.", "Fut-ce"),
        ("Quel que fut son âge, il marchait vite.", "fut"),
    ],
    "contexte-imperatif": [
        ("— Écoutes, après tout, ce n'est pas si grave.", "Écoutes"),
        ("— Écoutes, je ne sais pas quoi te dire.", "Écoutes"),
        ("— Écoutes, Marthe, je pars.", "Écoutes"),
        ("— Écoutes, Odalric !", "Écoutes"),
        ("— Laisses, Odalric, je m'en charge.", "Laisses"),
    ],
    "contexte-courrait": [
        ("Il mourrait d'envie de la revoir.", "mourrait"),
        ("Elle mourrait de faim.", "mourrait"),
        ("Le chien mourrait de soif.", "mourrait"),
        ("Il courrait dans la rue quand la pluie tomba.", "courrait"),
        ("Elle mourrait de faim et tremblait.", "mourrait"),
        ("Ils courraient vers le port et criaient.", "courraient"),
        ("Il parcourrait la lande et chantait.", "parcourrait"),
    ],
    "contexte-construction": [
        ("Il l'intima au silence.", "l'intima au"),
        ("Elle les intima au calme d'un geste.", "les intima au"),
        ("Il l'enjoignit à se taire.", "l'enjoignit à"),
        ("Elle les enjoignit à partir.", "les enjoignit à"),
        ("Il l'enjoignit de se taire.", "l'enjoignit"),
        ("Il les intima de sortir.", "les intima"),
        ("Il répugnait de mentir.", "de"),
        ("Elle s'efforçait à sourire.", "à"),
    ],
    "contexte-pris": [
        ("Il avait l'air d'un enfant prit en flagrant délit.", "prit"),
        ("Le voleur, prit en flagrant délit, avoua.", "prit"),
        ("Tel un gamin prit en flagrant délit de mensonge, il rougit.", "prit"),
    ],
    "contexte-cents": [
        ("Il avait neuf-cent ans.", "neuf-cent"),
        ("Il y avait là deux-cent chevaux.", "deux-cent"),
        ("Six cent ans plus tôt, rien n'existait.", "cent"),
    ],
    "contexte-lequel": [
        ("La table ronde et basse sur lequel il écrivait était bancale.", "lequel"),
        ("La lettre, écrite la veille, dans lequel il avouait tout, brûla.", "lequel"),
        ("Les lettres, très brèves, auxquels il répondit, sont perdues.", "auxquels"),
    ],
    "contexte-sense-cense": [
        ("Ils sont sensés le savoir.", "sensés"),
    ],
    "contexte-ou": [
        ("Le jour ou elle partit, il pleuvait.", "ou"),
        ("Là ou il allait, on le suivait.", "ou"),
        ("Il viendra tôt où tard.", "où"),
        ("C'est plus où moins vrai.", "où"),
    ],
}


if __name__ == "__main__":
    import os
    import sys
    import time
    sys.stdout.reconfigure(encoding="utf-8")
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import grammalecte
    from grammalecte.graphspell.tokenizer import Tokenizer
    checker = grammalecte.GrammarChecker("fr")
    spell = checker.getSpellChecker()
    engine = checker.getGCEngine()
    tokenizer = Tokenizer("fr")

    def run(text):
        raw = [e for e in engine.parse(text, "FR") if (e.get("sRuleId") or "").startswith("g")]
        return raw, find(spell, tokenizer, text, raw)

    failed = 0
    for rule in RULES:
        for text in RIGHT[rule]:
            raw, found = run(text)
            if found:
                failed += 1
                print("ECHEC juste relevée [" + rule + "] " + text + " -> " + str([(e["sRuleId"], text[e["nStart"]:e["nEnd"]]) for e in found]))
        for text, word in WRONG[rule]:
            raw, found = run(text)
            words = [text[e["nStart"]:e["nEnd"]] for e in found if e["sRuleId"] == rule]
            others = [(e["sRuleId"], text[e["nStart"]:e["nEnd"]]) for e in found if e["sRuleId"] != rule]
            if words != [word] or others:
                failed += 1
                print("ECHEC fautive [" + rule + "] " + text + " -> " + str(words) + " " + str(others)
                      + " ; Grammalecte : " + str([text[e["nStart"]:e["nEnd"]] for e in raw]))
    # La durée reste proportionnelle : un paragraphe de 5 000 mots.
    sentence = "Les lampes du vieux port s'allumaient une à une pendant que la marée descendait. "
    small = sentence * 40
    big = sentence * 400
    t0 = time.time(); find(spell, tokenizer, small, []); t1 = time.time(); find(spell, tokenizer, big, []); t2 = time.time()
    print("durée : %d mots %.0f ms, %d mots %.0f ms" % (len(small.split()), (t1 - t0) * 1000, len(big.split()), (t2 - t1) * 1000))
    print("OK" if not failed else str(failed) + " échec(s)")
    sys.exit(1 if failed else 0)
