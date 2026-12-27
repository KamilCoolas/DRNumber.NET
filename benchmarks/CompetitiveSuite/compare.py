"""Reconcile a real verify run against exact targets and the Binary model."""
from error_panel import *
from collections import defaultdict
def expected(fixture):
    for r in csv.DictReader(open(fixture)):
        x,y=(int(r['a']),int(r['b'])),(int(r['c']),int(r['d']))
        for policy in ('Binary','BestFraction'):
            for width in ('64','128'):
                spec=MODES['DR'+width+'-Binary']
                left,right=encode(x,spec),encode(y,spec)
                for i,q in enumerate(results(x,y)):
                    expected=None
                    if left is None or (i and right is None): status='input_overflow'
                    elif i==4 and not right[0]: status='rounded_divisor_zero'
                    else:
                        expected=encode(operate(i,left,right),spec) if i else left
                        status='result_overflow' if expected is None else 'ok'
                    guaranteed=left==x and (not i or right==y) and fits(*q)[spec[-1]]
                    yield (r['family'],r['split'],r['index'],width,policy,OPS[i]),q,status,expected,guaranteed
def reconcile(fixture,observations):
    from itertools import zip_longest
    counts=defaultdict(Counter)
    n=0
    for target,r in zip_longest(expected(fixture),observations):
        if not target or not r: raise ValueError('Missing or extra output')
        key,(a,b),status,pred,guaranteed=target
        if key!=tuple(r[:6]): raise ValueError(('Out of order',key,r[:6]))
        if (key[4]=='Binary' or key[-1]=='input') and status!=r[6]: raise ValueError(('Status',key))
        if guaranteed and r[6]!='ok': raise ValueError(('Missing exact case',key))
        if r[6] not in ('ok','input_overflow','result_overflow','rounded_divisor_zero'): raise ValueError(key)
        c=counts[key[:2]+key[3:]]
        c['n']+=1
        n+=1
        c[r[6]]+=1
        if r[6]!='ok': continue
        p,d=int(r[7]),int(r[8])
        if d<=0: raise ValueError(key)
        if key[4]=='Binary' and reduce_pair(p,d)!=pred: raise ValueError(('Binary mismatch',key))
        diff=abs(p*b-a*d)
        if guaranteed and diff: raise ValueError(('Lost exact case',key))
        c['exact']+=not diff
        for t in TOLS: c[t]+=diff*10**t<=max(abs(a),b)*d
    if n==0: raise ValueError('Empty run')
    return counts
if __name__=='__main__':
    sys.set_int_max_str_digits(20000)
    rows=csv.reader(open(sys.argv[2]))
    if next(rows)!=['family','split','index','width','policy','op','status','n','d']: raise ValueError('Unexpected header')
    data=reconcile(sys.argv[1],rows)
    w=csv.writer(sys.stdout,lineterminator='\n')
    keys=['n','exact','input_overflow','result_overflow','rounded_divisor_zero']
    w.writerow(['family','split','width','policy','op',*keys,*['tol_1e-'+str(t) for t in TOLS]])
    for key,c in data.items(): w.writerow([*key,*[c[k] for k in keys+TOLS]])
