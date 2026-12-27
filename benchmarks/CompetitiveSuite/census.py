"""Exact format coverage. Python 3.12. All targets reduced before fit tests."""
import argparse, csv, hashlib, math, random, sys
from pathlib import Path
from concurrent.futures import ProcessPoolExecutor

FAMILIES = dict(small_int=50000, large_int=50000, decimal=100000, precision_decimal=100000,
                small_ratio=100000, large_ratio=100000, scaled_ratio=100000, binary64=100000,
                binary113=100000, wide=100000, boundary=50000, mixed=50000)
FORMATS = ('float','double','decimal','DR64','DR128','binary128')
OPS = ('input','add','subtract','multiply','divide')
def reduce_pair(n,d):
    g=math.gcd(n,d)
    if d<0: g=-g
    return n//g,d//g

def draw(r,f):
    if f=='mixed': f=r.choice(tuple(FAMILIES)[:-1])
    u=r.randint
    e=0
    d=1
    if f=='small_int': n=u(1,10**6)
    elif f=='large_int': n=u(2**53,2**96-1)
    elif f=='decimal': n,d=u(1,10**9),10**u(1,6)
    elif f=='precision_decimal': n,d=u(10**18,2**96-1),10**u(10,28)
    elif f=='small_ratio': n,d=u(1,10000),u(2,10000)
    elif f=='large_ratio':
        b=u(25,75)
        n,d=u(1,2**b-1),u(2,2**b-1)
    elif f=='scaled_ratio': n,d,e=u(1,1000),u(2,1000),u(-600,600)
    elif f=='binary64':
        k=u(1,2046)
        n,e=2**52+r.getrandbits(52),k-1023-52
    elif f=='binary113': n,e=2**112+r.getrandbits(112),u(-900,900)-112
    elif f=='wide': n,e=u(1,65535),u(-18000,18000)
    elif f=='boundary':
        b=r.choice((24,52,53,112,113))
        n,e=4*(2**(b-1)+r.getrandbits(b-1))+u(1,3),u(-8,8)-b-1
    else: raise ValueError(f)
    if r.getrandbits(1): n=-n
    return reduce_pair(n<<max(0,e),d<<max(0,-e))

def fits(n,d):
    if n==0: return (True,)*6
    n=abs(n)
    v=(n&-n).bit_length()-1
    w=(d&-d).bit_length()-1
    a,b=n>>v,d>>w
    k=v-w
    l,h=a.bit_length(),b.bit_length()
    top=l+k-1
    dy=b==1
    single=dy and l<=24 and k>=-149 and top<=127
    double=dy and l<=53 and k>=-1074 and top<=1023
    quad=dy and l<=113 and k>=-16494 and top<=16383
    def rational(m,scale):
        return l<=m and h<=m and k-(m-l)<=scale-1 and k+(m-h)>=-scale
    dr64=(dy and l<=52 and k>=-1073 and top<=1023) or rational(28,32)
    dr128=(dy and l<=112 and k>=-16493 and top<=16383) or rational(58,512)
    dec=False
    if d.bit_length()<=94 and n.bit_length()<=96 and w<=28:
        p=0
        while b%5==0:
            b//=5
            p+=1
        s=max(p,w)
        dec=b==1 and s<=28 and n*(10**s//d)<2**96
    return single,double,dec,dr64,dr128,quad

def results(x,y):
    a,b=x
    c,d=y
    return (x,reduce_pair(a*d+c*b,b*d),reduce_pair(a*d-c*b,b*d),
            reduce_pair(a*c,b*d),reduce_pair(a*d,b*c))

def pairs(f,split,num):
    r=random.Random(20261226+100*list(FAMILIES).index(f)+int(split=='verification'))
    for i in range(num): yield draw(r,f),draw(r,f)

def calculate(args):
    f,split,num=args
    counts=[[[0,0,0] for _ in FORMATS] for _ in OPS]
    for x,y in pairs(f,split,num):
        left,right=fits(*x),fits(*y)
        both=tuple(a and b for a,b in zip(left,right))
        for oi,t in enumerate(results(x,y)):
            eligible=both if oi else left
            for row,ok,b in zip(counts[oi],fits(*t) if oi else left,eligible):
                row[0]+=ok
                row[1]+=b
                row[2]+=ok and b
    return [(f,split,o,m,num,*row) for o,group in zip(OPS,counts) for m,row in zip(FORMATS,group)]

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--jobs',type=int,default=3)
    parser.add_argument('--output',default='coverage.csv')
    parser.add_argument('--smoke',action='store_true')
    parser.add_argument('--fixtures',type=int,help='pairs per stratum per split to stdout')
    args=parser.parse_args()
    tasks=[(f,s,(100 if args.smoke else n)*w//5) for f,n in FAMILIES.items()
           for s,w in [('development',4),('verification',1)]]
    if args.fixtures:
        sys.set_int_max_str_digits(20000)
        print('family,split,index,a,b,c,d,DR64,DR128')
        for f,s,n in tasks:
            for i,((a,b),(c,d)) in enumerate(pairs(f,s,min(args.fixtures,n))):
                print(f,s,i,a,b,c,d,*map(int,fits(a,b)[3:5]),sep=',')
        sys.exit()
    out=Path(args.output)
    with ProcessPoolExecutor(args.jobs) as pool, out.open('w',newline='') as stream:
        writer=csv.writer(stream,lineterminator='\n')
        writer.writerow(['family','split','op','format','n','target_fits','operands_fit','all_fit'])
        for chunk in pool.map(calculate,tasks): writer.writerows(chunk)
    print(out,hashlib.sha256(out.read_bytes()).hexdigest())
