# Third-party data and code used by BornoTSF Pro

| Component | Where | Source | License |
|---|---|---|---|
| Avro phonetic regex grammar, Bangla word list (≈159k words), suffix table | `suggestion/RegexRules.inc`, `suggestion/SuffixTable.inc`, `assets/dictionary/words.txt` | OpenBangla Keyboard 1.5.1 (`data/regex.json`, `dictionary.json`, `suffix.json`), originally from Avro Keyboard / iAvro / ibus-avro | MPL-2.0 / GPL-3.0 (dual) |
| Suggestion algorithm (regex parser, suffix joining, candidate memory) | `suggestion/SuggestionEngine.cpp` | Ported from OpenBangla Keyboard 1.5.1 `RegexParser.cpp`, `PhoneticSuggestion.cpp`, `Database.cpp` — © Muhammad Mominul Huque | MPL-2.0 / GPL-3.0 (dual) |
| Word frequency ranking (bonus column in `words.txt`) | `assets/dictionary/words.txt`, `third_party_data/bn_50k.txt` | FrequencyWords by Hermit Dave (OpenSubtitles 2018, Bengali 50k) | CC BY-SA 4.0 |
| Next-word prediction (word pair counts) | `assets/dictionary/bigrams.txt` | Counted from Bangla Wikipedia article text (via the mm-crj/bn-wiki-scraper dump) plus hand-written everyday pairs; only pair counts are shipped, no article text | Wikipedia text is CC BY-SA 4.0; the derived counts are shared under the same licence |
| Extra Bangla words (~32k stems) | `assets/dictionary/words.txt`, `third_party_data/hunspell_bn_BD.dic` | Hunspell bn_BD dictionary (Ankur Bangla / LibreOffice dictionaries) | GPL-2.0-or-later (`third_party_data/hunspell_bn_BD.COPYING`) |
| Extra inflected Bangla forms + English word list with frequencies | `assets/dictionary/words.txt`, `assets/dictionary/english.txt`, `third_party_data/bn_full.txt`, `third_party_data/en_50k.txt` | FrequencyWords by Hermit Dave (OpenSubtitles 2018) | CC BY-SA 4.0 |
| Boost.Regex | build dependency (header-only) | boost.org | Boost Software License 1.0 |

`tools/gen_suggestion_data.py` regenerates the three generated files from the original data.
