import csv,json,pathlib
def read(name): return list(csv.DictReader(open(name+'.csv')))
data=[read(f) for f in ('summary','errors','beta3-replay')]
page=pathlib.Path('template.html').read_text()
pathlib.Path('DRNumber-benchmark.html').write_text(page.replace('/*DATA*/',json.dumps(data,ensure_ascii=True,separators=(',',':')).replace('<','\\u003c')))
