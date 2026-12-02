namespace Pero.Languages.Uk_UA.Components.Punctuation;

/// <summary>
/// Allocation-free 64-bit lexical, morphological, delimiter, and multi-word expression (MWE)
/// signal bitmask precomputed once per token during MorphologyStage for O(1) clause topology
/// construction and punctuation rule evaluation.
/// </summary>
[Flags]
public enum PunctuationTokenFlags : ulong
{
    None                         = 0UL,

    // --- Morphological Roles (Bits 0..13) ---
    IsFiniteVerb                 = 1UL << 0,
    IsInfinitive                 = 1UL << 1,
    IsGerund                     = 1UL << 2,   // VESUM advp -> PartOfSpeech.Adverb && Aspect != None
    IsParticiple                 = 1UL << 3,   // Adjective matching participle suffix/lemma
    IsCopula                     = 1UL << 4,   // бути, стати, здаватися, вважатися...
    IsPredicativeAdverb          = 1UL << 5,   // треба, можна, варто, холодно, сумно, -но/-то...
    IsImperativeCandidate        = 1UL << 6,   // Verb with Tense == None && (Person != None || Number != None)
    IsVocativeStrict             = 1UL << 7,   // All readings are Vocative Noun
    IsVocativePossible           = 1UL << 8,   // At least one reading is Vocative Noun
    IsNominativeNoun             = 1UL << 9,   // Noun or pronoun with Nominative reading
    IsPersonalPronoun            = 1UL << 10,  // я, ти, він, вона, воно, ми, ви, вони (Nominative)
    IsDemonstrativeCorrelative   = 1UL << 11,  // це, оце, то, ото, ось, такий, так, той, там, тоді
    IsProperNounCandidate        = 1UL << 12,  // Mid-sentence StartsUpper word
    IsGeneralizingWord           = 1UL << 13,  // всі, все, ніхто, ніщо, скрізь, усюди...

    // --- Conjunction & Discourse Subclasses (Bits 14..23) ---
    IsCoordinatingCopulative     = 1UL << 14,  // і, й, та
    IsCoordinatingDisjunctive    = 1UL << 15,  // або, чи, то, не то, чи то
    IsCoordinatingAdversative    = 1UL << 16,  // а, але, проте, однак, зате, хоч, хоча
    IsSubordinatingConjunction   = 1UL << 17,  // що, щоб, щоби, бо, оскільки, якщо, якби, доки, поки...
    IsRelativeConnective         = 1UL << 18,  // який, котрий, чий, хто, що, де, куди, звідки, коли...
    IsComparativeConjunction     = 1UL << 19,  // як, мов, мовби, наче, немов, неначе, ніби, буцімто, ніж
    IsAdditiveMarker             = 1UL << 20,  // а також, та й, ще й, а то й, причому, притому, зокрема...
    IsExplanatoryMarker          = 1UL << 21,  // тобто, себто, цебто, а саме, як-от, точніше, інакше...
    IsDetachedObjectPreposition  = 1UL << 22,  // крім, окрім, опріч, за винятком, поряд з, замість
    IsDerivedAdverbialPrep       = 1UL << 23,  // незважаючи на, всупереч, відповідно до, згідно з, попри...

    // --- Pragmatic & Speech-Act Signals (Bits 24..31) ---
    IsParentheticalStrict        = 1UL << 24,  // мабуть, по-перше, на жаль, отже, наприклад, безперечно...
    IsParentheticalAmbiguous     = 1UL << 25,  // звичайно, може, правда, здається, видно, нарешті, проте, однак...
    IsInterjection               = 1UL << 26,  // ой, гей, о, ах, ох, ай, ну...
    IsResponseParticle           = 1UL << 27,  // так, ні, еге, авжеж, аякже, гаразд, що ж
    IsInterrogativeWord          = 1UL << 28,  // чи, хіба, невже, хто, що, коли, де, чому, навіщо, скільки...
    IsSpeechReportingVerb        = 1UL << 29,  // сказати, запитати, відповісти, вигукнути, промовити...
    IsDegreeOrNegationModifier   = 1UL << 30,  // не, ні, майже, зовсім, цілком, просто, точно, буквально...
    IsAdverbializedGerund        = 1UL << 31,  // лежачи, сидячи, стоячи, мовчки, ідучи, замислившись...

    // --- Delimiter & Structural Signals (Bits 32..40) ---
    IsOpeningQuote               = 1UL << 32,
    IsClosingQuote               = 1UL << 33,
    IsStraightQuote              = 1UL << 34,
    IsOpeningBracket             = 1UL << 35,
    IsClosingBracket             = 1UL << 36,
    IsEmOrEnDash                 = 1UL << 37,
    IsListRubricMarker           = 1UL << 38,
    IsAbbrevNoDot                = 1UL << 39,  // кг, м, хв, грн, млн, млрд
    IsAbbrevDotRequired          = 1UL << 40,  // тис., коп., дол., проф., вул., буд., стор.

    // --- Multi-Word Expression (MWE) Overlay Flags (Bits 41..46) ---
    InsideNonCommaIdiom          = 1UL << 41,  // § 158.I.2 прим. 4, § 158.I.12 прим. 3а, § 158.II.3 прим. 4
    InsideCompoundSubordinator   = 1UL << 42,  // тому що, через те що, незважаючи на те що, для того щоб...
    InsideMultiWordParenthetical = 1UL << 43,  // з одного боку, власне кажучи, на мою думку, таким чином...
    InsidePairedConjOpening      = 1UL << 44,  // не тільки, не лише, не стільки, як, якщо не
    InsidePairedConjClosing      = 1UL << 45,  // а й, але й, так і, скільки, то
    HasSpellingOrArtifactClaim   = 1UL << 46,

    // --- Extended Disambiguation, Copula & Safety Signals (Bits 47..54) ---
    IsPredicativeCopulaCue       = 1UL << 47,  // це, оце, то, ото, ось, значить (§ 161.I.3)
    IsNonParentheticalFalseFriend= 1UL << 48,  // навіть, майже, нібито, принаймні, саме, адже...
    IsNumeral                    = 1UL << 49,
    IsOovToken                   = 1UL << 50,
    IsInsideProtectedEntity      = 1UL << 51,
    IsInsideQuotes               = 1UL << 52,
    IsInsideParentheses          = 1UL << 53,
    IsStrictModalPredicative     = 1UL << 54   // треба, потрібно, можна, варто, слід, необхідно, нема, немає, годі, пора
}
