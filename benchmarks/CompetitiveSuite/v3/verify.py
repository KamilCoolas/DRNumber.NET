"""Integrity checks for the checked-in evidence. Run with assertions enabled."""
import csv,math,statistics as st,hashlib
from pathlib import Path
assert __debug__
def rows(name):return list(csv.DictReader(open('data/'+name+'.csv')))
old=list(csv.reader(open('../v2/evidence/audit/accuracy.csv')))
new=list(csv.reader(open('data/replay.csv')))
assert new[0]==old[0] and sorted(old[1:])==sorted(r for r in new[1:] if r[1]!='fresh')
for fresh,n,oracle in [(False,24000000,45930),(True,28800,13869)]:
    group=[r for r in rows('replay') if (r['split']=='fresh')==fresh]
    assert sum(int(r['n']) for r in group)==n and sum(int(r['oracle']) for r in group)==oracle
    assert all(r['mismatch']=='0' for r in group)
assert len(rows('map'))==1216 and len(rows('witness'))==36
assert len(rows('operators'))==len(rows('operators2'))==320
assert len(rows('phases'))==182
assert len(rows('scalar-trace'))==320
assert len(rows('runtime/metrics'))==960 and len(rows('runtime-key/metrics'))==60
assert all(r['fallback']=='0' for r in rows('scalar-trace'))
assert len(Path('data/mutations.txt').read_text().splitlines())==79
assert len(Path('data/browser.txt').read_text().splitlines())==4
assert len(rows('scale'))==1304
for k in 'main confirm steady dual native basic controls control2 retest tieroff batch cleanBatch'.split():
    pairs=rows(k+'/pairs')
    data=rows(k+'/metrics')
    assert len(data)==len(pairs)*2
    for p,a,b in zip(pairs,data[::2],data[1::2]):
        assert all(p[x]==a[x]==b[x] for x in ('shape','type','op','config'))
        assert a['version']=='b3' and b['version']=='b4'
        assert a['n']==b['n']=='15'
        assert float(a['bytes']) or not float(b['bytes'])
        ratio=st.geometric_mean(float(p[x]) for x in ('r1','r2','r3'))
        assert math.isclose(ratio,float(p['speedup']))
        assert float(p['lower'])<=float(p['speedup'])<=float(p['upper'])
    print(k,len(pairs),round(st.median(1/float(p['speedup']) for p in pairs),4))
assert all(r['status'] in ['OK','RESOURCE_LIMIT','TIMEOUT'] for r in rows('scale'))
assert all(r['exact']=='1' for r in rows('sum-errors') if r['type'] in ['GMP','BigInteger','Scaled','ERational','Rationals'])
assert len(rows('comparison'))==691
print('PASS phase 2 evidence consistency')
