"""One rounded operation on rounded inputs. Structural model, no product timings."""
from census import *
from collections import Counter
import statistics
MODES={'double':(53,-1074,1023,1),'DR64-Binary':(52,-1073,1023,3),
       'DR128-Binary':(112,-16493,16383,4),'binary128':(113,-16494,16383,5)}
TOLS=[3,6,9,12,15,18,24,28,32]
def encode(q,spec):
    n,d=q
    p,low,high,idx=spec
    if fits(n,d)[idx]: return q
    a=abs(n)
    e=a.bit_length()-d.bit_length()
    if a<<max(0,-e)<d<<max(0,e): e-=1
    if e>high: return None
    j=max(low,e+1-p)
    den=d<<max(j,0)
    z,r=divmod(a<<max(-j,0),den)
    z+=2*r>den or (2*r==den and z%2)
    if z.bit_length()+j>high+1: return None
    return reduce_pair((-z if n<0 else z)<<max(0,j),1<<max(-j,0))
def operate(i,x,y):
    a,b=x
    c,d=y
    if i==1: return reduce_pair(a*d+c*b,b*d)
    if i==2: return reduce_pair(a*d-c*b,b*d)
    if i==3: return reduce_pair(a*c,b*d)
    return reduce_pair(a*d,b*c)
def measure(job):
    f,num=job
    out=[]
    for mode,spec in MODES.items():
        stats=[Counter() for _ in OPS]
        logs=[[] for _ in OPS]
        for x,y in pairs(f,'verification',num):
            left=encode(x,spec)
            right=encode(y,spec)
            for i,(a,b) in enumerate(results(x,y)):
                c=stats[i]
                if left is None or (i and right is None):
                    c['input_overflow']+=1
                    continue
                if i==4 and not right[0]:
                    c['rounded_divisor_zero']+=1
                    continue
                z=encode(operate(i,left,right),spec) if i else left
                if z is None:
                    c['result_overflow']+=1
                    continue
                n,d=z
                if not n and a: c['nonzero_to_zero']+=1
                diff=abs(n*b-a*d)
                if not diff:
                    c['exact']+=1
                    continue
                norm=d*max(abs(a),b)
                logs[i].append(math.log2(diff)-math.log2(norm))
                for t in TOLS:
                    if diff*10**t>norm: break
                    c[t]+=1
        for op,c,errors in zip(OPS,stats,logs):
            errors.sort()
            assert c['exact']+len(errors)+sum(c[k] for k in ('input_overflow','rounded_divisor_zero','result_overflow'))==num
            out.append([f,op,mode,num,c['exact'],c['input_overflow'],c['result_overflow'],c['rounded_divisor_zero'],c['nonzero_to_zero'],
                        *[c['exact']+c[t] for t in TOLS],len(errors),*[round(errors[math.ceil(q*len(errors))-1],5) if errors else '' for q in (.5,.95,.99,1)]])
    return out
if __name__=='__main__':
    with ProcessPoolExecutor(5) as pool, open('errors.csv','w') as stream:
        w=csv.writer(stream,lineterminator='\n')
        w.writerow(['family','op','model','n','exact','input_overflow','result_overflow','rounded_divisor_zero','nonzero_to_zero',
                    *['tol_1e-'+str(t) for t in TOLS],'finite_inexact','log2_norm_err_inexact_p50','p95','p99','max'])
        for chunk in pool.map(measure,[(f,n//5) for f,n in FAMILIES.items()]): w.writerows(chunk)
