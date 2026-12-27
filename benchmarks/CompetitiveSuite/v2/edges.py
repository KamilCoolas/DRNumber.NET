"""Directed witnesses outside the random nonzero population."""
from fractions import Fraction as F
import math
from audit import Counter, defaultdict, sys, subprocess, inspect, encode, fits

def q(x):
    return F(x).as_integer_ratio()

cases=[(0,-1),(-1,1),(F(-1,3),F(-1,3)),(F(6,-8),F(-3,4))]
for bits,index in ((28,3),(58,4)):
    m=math.isqrt(((1<<bits)-1)//2)
    assert m=={28:11585,58:379625062}[bits]
    a,b=F(m+1,m),F(m,m+1)
    z=a+b
    print(m,2*m*m,z)
    assert z.numerator==2*m*m+2*m+1>=(1<<bits) and z.denominator==m*(m+1)
    assert z.denominator & (z.denominator-1) and not fits(*q(z))[index]
    for sign in (-1,1):
        cases.extend([(a,sign*b),(F(m,m-1),sign*F(m-1,m))])
for p,low,hi,i in [(24,-149,127,0),(53,-1074,1023,1),(113,-16494,16383,5),
                   (52,-1073,1023,3),(112,-16493,16383,4)]:
    tiny=F(2)**low
    ulp=F(2)**(hi+1-p)
    top=(2**p-1)*ulp
    one=F(2)**(1-p)
    for sign in (-1,1):
        for x,y in [(tiny/2,0),(tiny,tiny),(3*tiny/2,2*tiny),(5*tiny/2,2*tiny),
                    (1+one/2,1),(1+3*one/2,1+2*one),(top,top),(top+ulp/4,top),
                    (top+ulp/2,None),(2**(hi+1),None)]:
            assert encode(q(x*sign),(p,low,hi,i))==(None if y is None else q(y*sign))
            if i in (3,4): cases.append((sign*x,2))
for x,b in [(F(1,10**28),True),(F(1,10**29),False),(F(1,3),False),(2**96-1,True),
            (2**96,False),(F(2**96-1,10**28),True),(F(2**96+1,10**28),False)]:
    assert fits(*q(x))[2]==b
    cases.append((x,-1))
lines=[' '.join(format(k,'x') for k in (*q(x),*q(y)))+' 1\n' for x,y in cases]
rows=subprocess.check_output(['dotnet',sys.argv[1],'audit'],input=''.join(lines),text=True)
counts=defaultdict(Counter)
def fail(*why): raise AssertionError((i,why))
for i,((x,y),row) in enumerate(zip(cases,rows.splitlines(),strict=True)):
    inspect(q(x),q(y),row.split(),counts,fail)
print('directed pairs',len(cases),'passed')
# The frozen generator excludes zero divisors and always normalizes the sign.
from audit import decode
for line,x in [('6 -8 0 1 0',(-3,4)),('-6 -8 0 1 0',(3,4)),('0 -2 0 1 0',(0,1))]:
    r=subprocess.check_output(['dotnet',sys.argv[1],'audit'],input=line+'\n',text=True).split()
    for start,w in ((0,64),(14,128)):
        for off in (2,8):
            assert [decode(v,w) for v in r[start+off:start+off+6]]==[x,(0,1),x,x,(0,1),'Z']
print('unreduced inputs, denominator sign, canonical zero and division by zero passed')
# Check that a corrupted right operand, exact flag, Binary result or oracle is detected.
probe=subprocess.check_output(['dotnet',sys.argv[1],'audit'],input='1 3 2 7 1\n',text=True).split()
for position,damaged in [(1,'-'),(3,'0'),(5,'O'),(8,probe[8].split('/')[0]+'/0'),(22,'0')]:
    broken=probe.copy()
    broken[position]=damaged
    errors=[]
    inspect((1,3),(2,7),broken,defaultdict(Counter),lambda *why:errors.append(why))
    assert errors
print('five injected errors detected')
