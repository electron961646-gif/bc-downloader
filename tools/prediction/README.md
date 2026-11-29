# Next-word data

`assets/dictionary/bigrams.txt` is built from Bangla Wikipedia text (CC BY-SA; the
wikiextractor dump in github.com/mm-crj/bn-wiki-scraper `text.tar.bz2`) plus a few
hand-written conversational pairs.

1. Extract `text.tar.bz2` to `/tmp/bntext`
2. `python3 bigrams.py`  (counts word pairs inside sentences)
3. `python3 build.py`    (keeps the 6 most common next words for each word)

The keyboard also learns the user's own word pairs (`%APPDATA%\BornoTSF\user-bigrams.txt`);
those always rank above the shipped data.
