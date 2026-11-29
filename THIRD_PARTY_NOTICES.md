# Third-party data and code used by BornoTSF Pro

| Component | Where | Source | License |
|---|---|---|---|
| Avro phonetic regex grammar, Bangla word list (≈159k words), suffix table | `suggestion/RegexRules.inc`, `suggestion/SuffixTable.inc`, `assets/dictionary/words.txt` | OpenBangla Keyboard 1.5.1 (`data/regex.json`, `dictionary.json`, `suffix.json`), originally from Avro Keyboard / iAvro / ibus-avro | MPL-2.0 / GPL-3.0 (dual) |
| Suggestion algorithm (regex parser, suffix joining, candidate memory) | `suggestion/SuggestionEngine.cpp` | Ported from OpenBangla Keyboard 1.5.1 `RegexParser.cpp`, `PhoneticSuggestion.cpp`, `Database.cpp` — © Muhammad Mominul Huque | MPL-2.0 / GPL-3.0 (dual) |
| Word frequency ranking (bonus column in `words.txt`) | `assets/dictionary/words.txt`, `third_party_data/bn_50k.txt` | FrequencyWords by Hermit Dave (OpenSubtitles 2018, Bengali 50k) | CC BY-SA 4.0 |
| Boost.Regex | build dependency (header-only) | boost.org | Boost Software License 1.0 |

`tools/gen_suggestion_data.py` regenerates the three generated files from the original data.
