import collections, math, re
nx = collections.defaultdict(list)
for l in open('bi.tsv', encoding='utf-8'):
    a, b, c = l.rstrip('\n').split('\t'); nx[a].append((int(c), b))
# conversational seeds (hand written) - weight high so they lead
seed = {
 'আমি': ['তোমাকে', 'ভালো', 'জানি', 'আছি', 'যাব', 'চাই'],
 'তুমি': ['কেমন', 'কি', 'কোথায়', 'কখন', 'আমার'],
 'আপনি': ['কেমন', 'কি', 'কোথায়', 'কখন'],
 'কেমন': ['আছো', 'আছেন', 'আছিস', 'লাগছে'],
 'ভালো': ['আছি', 'আছেন', 'থাকবেন', 'থেকো', 'লাগছে'],
 'শুভ': ['সকাল', 'রাত্রি', 'জন্মদিন', 'কামনা', 'বিবাহবার্ষিকী'],
 'ধন্যবাদ': ['আপনাকে', 'তোমাকে', 'সবাইকে'],
 'কি': ['খবর', 'অবস্থা', 'করছো', 'করছেন', 'হয়েছে'],
 'আসসালামু': ['আলাইকুম'],
 'ওয়ালাইকুম': ['আসসালাম'],
 'অনেক': ['ধন্যবাদ', 'ভালো', 'দিন', 'সুন্দর'],
 'আজ': ['কি', 'আমি', 'আমার', 'সকালে', 'রাতে'],
 'কাল': ['সকালে', 'রাতে', 'দেখা', 'আসবো'],
 'আমার': ['নাম', 'মনে', 'কাছে', 'জন্য', 'বাড়ি'],
 'তোমার': ['নাম', 'জন্য', 'কথা', 'সাথে'],
 'আপনার': ['নাম', 'জন্য', 'সাথে', 'কাছে'],
 'কোথায়': ['আছো', 'আছেন', 'যাবে', 'যাচ্ছো'],
 'দেখা': ['হবে', 'করো', 'করবো'],
 'জন্মদিনের': ['শুভেচ্ছা', 'অনেক'],
 'ঈদ': ['মোবারক'],
 'খুব': ['ভালো', 'সুন্দর', 'খুশি'],
 'এখন': ['কি', 'আমি', 'কোথায়'],
}
out = []
kept = 0
for a, lst in nx.items():
    total = sum(c for c, _ in lst)
    if total < 5: continue
    lst.sort(reverse=True)
    out.append((a, lst[:6])); kept += 1
d = {a: dict((b, c) for c, b in lst) for a, lst in out}
for a, ws in seed.items():
    m = d.setdefault(a, {})
    top = max(m.values()) if m else 10
    for i, w in enumerate(ws[:4]):
        m[w] = max(m.get(w, 0), top * 2 + (4 - i))
with open('/home/claude/BornoTSF/assets/dictionary/bigrams.txt', 'w', encoding='utf-8', newline='\n') as f:
    f.write('# BornoTSF next-word data: word<TAB>next count|next count...  (Bangla Wikipedia, CC BY-SA, + hand-written seeds)\n')
    for a in sorted(d):
        items = sorted(d[a].items(), key=lambda kv: -kv[1])[:6]
        f.write(a + '\t' + '|'.join('%s %d' % (b, c) for b, c in items) + '\n')
print('prev words', len(d))
