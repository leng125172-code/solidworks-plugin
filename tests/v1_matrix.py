"""Validate the hard scope and publish a readable projection. Never grant acceptance."""
from collections import Counter
import csv
from hashlib import sha256
from pathlib import Path
import sys

ROOT=Path(__file__).resolve().parents[1]
DOC=ROOT/'docs'
SOURCES={'E':ROOT/'examples/README.md','S':DOC/'StructureTests.md','F':DOC/'Features.md'}
FIELDS='ID 里程碑 来源 类型 预期 视图要求 设计依据 几何 加工面 贯穿 深度 余厚 数量 语义 原生关联 SLDDRW SLDPRT 背视 剖面 改模重开 拦截 PDF 视觉 实印 证据版本 状态'.split()
STATES='已通过 部分 未开发 失败 待人工验收'.split()
GATES=FIELDS[7:-2]
SCOPE='5d2471188f6c1e18021dfbb6b86032283eb6ebf9639e7c04afe7483c51066840'

def load():
    with (DOC/'V1Matrix.csv').open(encoding='utf-8',newline='') as f:
        reader=csv.DictReader(f)
        if reader.fieldnames!=FIELDS:
            raise ValueError('schema')
        return list(reader)

def scope(rows):
    return sha256('\n'.join('|'.join(r[k] for k in FIELDS[:7]) for r in rows).encode()).hexdigest()

def check(rows):
    if len({r['ID'] for r in rows})!=len(rows) or scope(rows)!=SCOPE:
        raise ValueError('scope change or duplicate ID')
    refs=set()
    for r in rows:
        if list(r)!=FIELDS or not all(r.values()) or r['状态'] not in STATES:
            raise ValueError(r['ID'])
        refs.update(r['来源'].split())
        for key in GATES:
            if r[key] not in {'待验','部分','失败','待人工验收','参考','已通过'}:
                raise ValueError((r['ID'],key))
        if any(r[k] in ('部分','已通过','失败','参考') for k in GATES) and r['证据版本']=='—':
            raise ValueError('missing evidence')
        if any(r[k]=='失败' for k in GATES) and r['状态']!='失败':
            raise ValueError('hidden failure')
        # The baseline contains no signed record. Formal promotion requires a
        # separate release audit, never just edits to the status cells.
        if r['状态'] in ('已通过','待人工验收') or any(r[k]=='已通过' for k in GATES):
            raise ValueError('no audited release evidence')
    for prefix,path in SOURCES.items():
        lines=path.read_text().splitlines()
        for i,s in enumerate(lines,1):
            if not s.startswith('|') or s.startswith('|-') or (i<len(lines) and lines[i].startswith('|-')):
                continue
            if prefix+str(i) not in refs:
                raise ValueError('unmapped table row '+prefix+str(i))
    return Counter(r['状态'] for r in rows)

def render(rows):
    counts=check(rows)
    out=['# V1 全量验收矩阵','',
         '[目标、证据和里程碑](V1Scope.md) · [完整 26 列 CSV](V1Matrix.csv)','',
         f'共 {len(rows)} 项。'+'，'.join(f'{k} {counts[k]}' for k in STATES)+'。行数包括独立样件与专项检查，不代表功能完成率。','',
         'D 为历史安装包，C 为当前先行包。参考和探针只作线索。点击来源可查看对应原文。下表列出有记录的检查维度，未列项一律待验，视觉与实印均待人工验收。']
    for m in sorted({r['里程碑'] for r in rows}):
        out+=['','## '+m,'','|编号|类型|逐项预期|已有部分证据|版本或样件|状态|来源|','|---|---|---|---|---|---|---|']
        for r in rows:
            if r['里程碑']!=m: continue
            links=' '.join('U' if v=='U' else f'[{v}]({SOURCES[v[0]].relative_to(ROOT) if v[0]!="E" else "../examples/README.md"}#L{v[1:]})' for v in r['来源'].split())
            links=links.replace('(docs/','(')
            seen='、'.join(k for k in GATES if r[k]=='部分') or '—'
            out.append('|'+'|'.join([r['ID'],r['类型'],r['预期'],seen,r['证据版本'],r['状态'],links])+'|')
    return '\n'.join(out)+'\n'

if __name__=='__main__':
    rows=load()
    path=DOC/'V1Matrix.md'
    content=render(rows)
    if sys.argv[1:]==['--write']:
        path.write_text(content)
    elif content!=path.read_text():
        raise SystemExit('matrix projection out of date')
    print(len(rows),check(rows))
