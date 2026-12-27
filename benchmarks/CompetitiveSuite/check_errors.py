from error_panel import *
from fractions import Fraction
import operator
def hardware(q):
    try:
        x=float(Fraction(*q))
        if not math.isfinite(x): return None
        return x.as_integer_ratio()
    except OverflowError: return None
def check():
    count=0
    for f in FAMILIES:
        for x,y in pairs(f,'verification',250):
            a,b=hardware(x),hardware(y)
            assert a==encode(x,MODES['double']) and b==encode(y,MODES['double'])
            count+=2
            if a is None or b is None: continue
            for i,op in enumerate((operator.add,operator.sub,operator.mul,operator.truediv),1):
                if i==4 and not b[0]: continue
                actual=op(float(Fraction(*a)),float(Fraction(*b)))
                assert encode(operate(i,a,b),MODES['double'])==(actual.as_integer_ratio() if math.isfinite(actual) else None)
                count+=1
    print(count,'binary64 checks')
    rows=list(csv.DictReader(open('errors.csv')))
    assert len(rows)==len(FAMILIES)*len(MODES)*len(OPS)
    cov={(r['family'],r['op'],r['format']):r for r in csv.DictReader(open('coverage.csv')) if r['split']=='verification'}
    for row in rows:
        mode=row['model'].split('-')[0]
        record=cov[row['family'],row['op'],mode]
        assert int(record['all_fit'])<=int(row['exact'])<=int(record['target_fits'])
        if row['op']=='input': assert row['exact']==record['target_fits']
        metrics=[int(row['n'])]+[int(row['tol_1e-'+str(t)]) for t in TOLS]+[int(row['exact'])]
        assert metrics==sorted(metrics,reverse=True)
    print(len(rows),'error rows reconciled')
if __name__=='__main__': check()
