"""Check V1 acceptance evidence. No gate is inferred from a reference fixture."""
from collections import Counter
import csv
from hashlib import sha256
import json
from pathlib import Path
import re
import sys

ROOT=Path(__file__).resolve().parents[1]
DOC=ROOT/'docs'
SOURCES={'E':ROOT/'examples/README.md','S':DOC/'StructureTests.md','F':DOC/'Features.md'}
SPEC='ID 里程碑 来源 类型 预期 视图要求 设计依据 样件编号'.split()
NATIVE=('几何 尺寸 加工面 贯穿 深度 余厚 数量 语义 原生关联 SLDDRW SLDDRW关联 SLDPRT SLDPRT关联 '
        '主视 俯视 侧视 轴测 背视 剖面 局部视图 改模重开 重复执行 拦截 PDF').split()
HUMAN=['视觉','实印','工程师实操']
CLOUD=['研发云']
GATES=NATIVE+HUMAN+CLOUD
PROVENANCE='证据版本 基线commit 构建commit 安装包SHA256 DLL_SHA256 探针SHA256 测试证据 验收记录SHA256'.split()
FIELDS=SPEC+GATES+PROVENANCE+['状态']
STATES='已通过 部分通过 未开发 失败 原生通过 待人工验收 待研发云验收'.split()
SCOPE='fafd2ca4401a1f32e94d2c85a60f552a8d7395cd85493e0787aa7a81f072da3a'
UNKNOWN='待核'
# Inner installer archives, not the outer engineering handoff ZIP.
PACKAGES={
    'C':('2407040893d0848927f1dd143379f49ad3e4e6764727e580b415b7ce133f3856',
         '342a97b1ef593ec29954529c05c31a01df5d55ca316a2fd8893b709a96d72237'),
    'D':('12fc2d5b48a49a586c205123b8d07d621d7f439070b3f084b10e223df66a67a4',
         'cfd12a3eb06037afd40586a774d8092edb16319e7d405dc12b710c5bfabdda47')
}


def load():
    with (DOC/'V1Matrix.csv').open(encoding='utf-8',newline='') as f:
        reader=csv.DictReader(f)
        if reader.fieldnames!=FIELDS:
            raise ValueError('schema')
        return list(reader)


def scope(rows):
    text=json.dumps([[r[k] for k in SPEC] for r in rows],ensure_ascii=False)
    return sha256(text.encode()).hexdigest()


def require(ok,reason):
    if not ok:
        raise ValueError(reason)


def digest(value,size=64):
    return re.fullmatch('[a-f0-9]{'+str(size)+'}',value) and len(set(value))>1


def verify_record(row,passed):
    """A promotion requires a hashed, sanitized per-case record under source control."""
    code=row['ID']
    for key in ['构建commit','安装包SHA256','DLL_SHA256','验收记录SHA256']:
        require(row[key]!=UNKNOWN,(code,key))
    require(row['证据版本'].startswith('安装版/') and row['测试证据'] not in ('—',UNKNOWN),code)
    path=DOC/'V1Evidence'/(code+'.json')
    require(path.is_file() and not path.is_symlink(),(code,'missing audit record'))
    raw=path.read_bytes()
    require(sha256(raw).hexdigest()==row['验收记录SHA256'],(code,'record digest'))
    data=json.loads(raw)
    require(isinstance(data,dict),(code,'audit format'))
    for key in ['ID','样件编号','构建commit','安装包SHA256','DLL_SHA256','证据版本','测试证据']:
        require(data.get(key)==row[key],(code,key))
    require(data.get('SOLIDWORKS')=='2021 SP5.1',(code,'revision'))
    proofs=data.get('逐项证据',{})
    require(isinstance(proofs,dict) and set(proofs)==passed,(code,'proof coverage'))
    for key,proof in proofs.items():
        require(isinstance(proof,dict) and proof.get('结论')==row[key],(code,key))
        for field in ['运行编号','预期','实测','证据SHA256']:
            value=proof.get(field)
            require(isinstance(value,str) and value.strip() and value not in ('—',UNKNOWN),(code,key,field))
        require(digest(proof['证据SHA256']),(code,key,'proof digest'))
        if row[key]=='审定不适用':
            reason=proof.get('审定理由')
            require(isinstance(reason,str) and reason.strip() and reason!=UNKNOWN,(code,key,'missing rationale'))
    for entry in ('SLDDRW','SLDPRT'):
        if entry+'关联' in passed:
            require(entry in passed and proofs[entry]['运行编号']==proofs[entry+'关联']['运行编号'],
                    (code,entry,'association mismatch'))
    if {'SLDDRW','SLDPRT'}<=passed:
        require(proofs['SLDDRW']['运行编号']!=proofs['SLDPRT']['运行编号'],(code,'entry reuse'))


def check_result(row):
    code=row['ID']
    state=row['状态']
    for key in PROVENANCE:
        if key.endswith(('commit','SHA256')):
            require(row[key]==UNKNOWN or digest(row[key],40 if key.endswith('commit') else 64),(code,key))
    version=row['证据版本'].split('/')
    pair=row['安装包SHA256'],row['DLL_SHA256']
    if version[0] in PACKAGES:
        require(pair==PACKAGES[version[0]],(code,'package mismatch'))
    if version[0]=='探针':
        require(len(version)==3 and row['探针SHA256']!=UNKNOWN and
                row['探针SHA256'][:8].upper()==version[1] and pair==(UNKNOWN,UNKNOWN),
                (code,'probe build mismatch'))
    for key in GATES:
        options={'待验','部分','失败','已通过'}
        if key in HUMAN:
            options.update(['待人工验收','验收中'])
        if key in CLOUD:
            options.add('待研发云验收')
        if key=='几何':
            options.add('参考')
        if key in ('贯穿','深度','余厚','俯视','背视','剖面','局部视图') and key not in row['视图要求']:
            options.add('审定不适用')
        require(row[key] in options,(code,key))
    passed={k for k in GATES if row[k] in ('已通过','审定不适用')}
    if passed:
        verify_record(row,passed)
    else:
        require(row['验收记录SHA256']==UNKNOWN,(code,'stale audit'))
    if passed or any(row[k] in ('部分','失败','参考') for k in GATES):
        require(all(row[k] not in ('—',UNKNOWN) for k in ('证据版本','测试证据')),(code,'missing evidence'))
    native=set(NATIVE)<=passed
    human=set(HUMAN)<=passed
    require(native or not (passed.intersection(HUMAN) or any(row[k]=='验收中' for k in HUMAN)),(code,'early signoff'))
    require(human or not passed.intersection(CLOUD),(code,'early pilot'))
    if any(row[k]=='失败' for k in GATES):
        expected='失败'
    elif not native:
        expected='部分通过' if passed or any(row[k]=='部分' for k in GATES) else '未开发'
    elif not human:
        expected='待人工验收' if passed.intersection(HUMAN) or any(row[k]=='验收中' for k in HUMAN) else '原生通过'
    else:
        expected='已通过' if set(CLOUD)<=passed else '待研发云验收'
    require(state==expected,(code,state,expected))


def check(rows):
    refs=set()
    for r in rows:
        require(list(r)==FIELDS and all(isinstance(v,str) and v.strip() for v in r.values()),'row schema')
        require(re.fullmatch('[A-Z][0-9]{2,3}',r['ID']) and r['状态'] in STATES,r['ID'])
        refs.update(r['来源'].split())
        check_result(r)
    require(len({r['ID'] for r in rows})==len(rows) and scope(rows)==SCOPE,'scope change or duplicate ID')
    for prefix,path in SOURCES.items():
        lines=path.read_text().splitlines()
        for i,s in enumerate(lines,1):
            if not s.startswith('|') or s.startswith('|-') or (i<len(lines) and lines[i].startswith('|-')):
                continue
            require(prefix+str(i) in refs,'unmapped table row '+prefix+str(i))
    return Counter(r['状态'] for r in rows)


def render(rows):
    counts=check(rows)
    out=['# V1 全量验收矩阵','',
         f'[目标、证据和里程碑](V1Scope.md) · [完整 {len(FIELDS)} 列 CSV](V1Matrix.csv)','',
         f'共 {len(rows)} 项。'+'，'.join(f'{k} {counts[k]}' for k in STATES)+'。行数包括独立样件与专项检查，不代表功能完成率。','',
         'D 为历史安装包，C 为先行包。参考和探针仅供定位。基线 commit 指首次台账或参考源，不能代替构建 commit。待核表示没有可靠绑定。两入口分别记录运行和原生关联。完整字段和哈希见 CSV。通过项的运行编号见对应验收记录。']
    for m in sorted({r['里程碑'] for r in rows}):
        out+=['','## '+m,'','|编号|类型|逐项预期|补标 / 新建|局部记录|版本或样件|状态|来源|','|---|---|---|---|---|---|---|---|']
        for r in rows:
            if r['里程碑']!=m: continue
            links=' '.join('U' if v=='U' else f'[{v}]({SOURCES[v[0]].name if v[0]!="E" else "../examples/README.md"}#L{v[1:]})' for v in r['来源'].split())
            seen='、'.join(k+('失败' if r[k]=='失败' else '') for k in GATES
                          if k not in ('SLDDRW','SLDPRT') and r[k] in ('部分','失败')) or '—'
            entries=r['SLDDRW']+' / '+r['SLDPRT']
            out.append('|'+'|'.join([r['ID'],r['类型'],r['预期'],entries,seen,r['证据版本'],r['状态'],links])+'|')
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
