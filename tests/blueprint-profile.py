import sys,zipfile,json,collections,re,time
start=time.perf_counter()
z=zipfile.ZipFile(sys.argv[1])
entries={}; picks={};progress={};eligible=set(); kinds=collections.Counter()
for f in z.infolist():
 if not f.filename.endswith('.jbp'):continue
 b=z.read(f)
 m=re.search(rb'"AssetId": "([0-9a-f]{32})"',b[:110])
 if not m:continue
 k=m[1].decode()
 if b'"m_AllFeatures"' in b or b'BlueprintProgression"' in b[:300] or b'BlueprintFeatureReplaceSpellbook"' in b[:300] or b'AddSpellbookLevel"' in b:
  data=json.loads(b)['Data']
  if 'm_AllFeatures' in data and data['m_AllFeatures'] and 0<len(data['m_AllFeatures'])<=250:
   kinds[data['$type'].split(', ')[-1]]+=1
   picks[k]=[ref[-32:] for ref in data['m_AllFeatures'] if ref]
  if data['$type'].endswith('BlueprintProgression'):
   progress[k]=[ref[-32:] for lev in data.get('LevelEntries') or [] for ref in lev.get('m_Features') or [] if ref]
  if data['$type'].endswith('BlueprintFeatureReplaceSpellbook') or any(c and c.get('$type','').endswith('AddSpellbookLevel') for c in (data.get('Components') or [])):
   eligible.add(k)
 entries[k]=f.filename
eligible.update(k for k,v in progress.items() if eligible.intersection(v))
print(kinds)
refs=[r for p in picks.values() for r in p]
hit=[k for k,v in picks.items() if eligible.intersection(v)]
print('catalog',len(entries),'selections',len(picks),'references',len(refs),'distinct',len(set(refs)),'missing',len(set(refs)-entries.keys()),'progressions',sum(r in progress for r in refs),'potential pickers',len(hit),'no spellbook candidates',sum(len(v) for v in picks.values() if not eligible.intersection(v)))
print('examples',[entries[k].split('/')[-1] for k in hit[:18]],'elapsed',time.perf_counter()-start)
if len(sys.argv)>2:
 with open(sys.argv[2],'w') as out:out.writelines(i+'\n' for i in refs)
