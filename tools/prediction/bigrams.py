import json, re, os, sys, collections, glob, time
files = sorted(glob.glob('/tmp/bntext/text/*/wiki_*'))
word = re.compile('[\u0980-\u09E5\u09F0-\u09FF\u200C\u200D]+')   # Bangla letters (no digits)
split = re.compile('[।॥?!.,;:()\\[\\]"“”‘’\'\\-–—\n/|]+')
uni = collections.Counter(); bi = collections.Counter()
t0 = time.time()
for i, f in enumerate(files):
    for line in open(f, encoding='utf-8'):
        try: text = json.loads(line)['text']
        except Exception: continue
        for seg in split.split(text):
            toks = seg.split()
            prev = None
            for t in toks:
                if word.fullmatch(t):
                    uni[t] += 1
                    if prev: bi[prev + '\t' + t] += 1
                    prev = t
                else:
                    prev = None
    if i % 40 == 39:
        # lossy pruning keeps memory bounded
        for k in [k for k, v in bi.items() if v < 2]: del bi[k]
        print(i + 1, len(files), len(uni), len(bi), int(time.time() - t0), flush=True)
json.dump({'uni': uni.most_common(300000)}, open('uni.json', 'w', encoding='utf-8'), ensure_ascii=False)
with open('bi.tsv', 'w', encoding='utf-8') as o:
    for k, v in bi.items():
        if v >= 3: o.write('%s\t%d\n' % (k, v))
print('done', len(bi), int(time.time() - t0))
