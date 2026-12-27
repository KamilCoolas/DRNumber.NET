from compare import *
import subprocess,tempfile
sys.set_int_max_str_digits(20000)
for w,fmt,bound in ((28,3,11585),(58,4,379625062)):
    assert math.isqrt((2**w-1)//2)==bound
    x,y=(bound+1,bound),(bound,bound+1)
    assert fits(*x)[fmt] and fits(*y)[fmt]
    assert not fits(*results(x,y)[1])[fmt]
with tempfile.TemporaryDirectory(dir='.') as folder:
    f=Path(folder)/'fixtures.csv'
    with f.open('w') as stream:
        subprocess.run([sys.executable,'census.py','--fixtures','20'],stdout=stream,check=True)
    def simulate():
        for key,q,status,pred,guaranteed in expected(f):
            yield [*key,status,*map(str,pred or ('',''))]
    assert sum(c['n'] for c in reconcile(f,simulate()).values())==9600
    def bad():
        for i,r in enumerate(simulate()):
            if not i: r[-2]='0'
            yield r
    try: reconcile(f,bad())
    except ValueError: print('Synthetic round trip passed, corruption detected')
    else: raise AssertionError
