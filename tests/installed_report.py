"""Write an offline Markdown report from fully archived installation cycles."""
import argparse
from contextlib import redirect_stdout
from datetime import datetime
import json
import math
from pathlib import Path
import re
import sys

from audit_installed import audit, DRAW, RESTART
from check_drawing import require
from installed_series import duration, output_folder, recheck, validate


def instant(value):
    t=datetime.fromisoformat(value)
    require(t.tzinfo is not None,'missing timezone')
    return t


def measurements(row):
    start,close,observed,end=[instant(row[k]) for k in
                              ('startedAt','closeRequestedAt','observedAt','finishedAt')]
    require(start<close<=observed<end,'exit timeline')
    after=(end-observed).total_seconds()
    require(after>=row['observationSeconds']>=10,'short exit observation')
    samples=row['monitorSamples']
    require(len(samples)>=3,'missing samples')
    first=samples[0]
    require(type(first['pid']) is int and first['pid']>0 and instant(first['started'])<=instant(first['at']),
            'monitor identity')
    prev=None
    for sample in samples:
        require((sample['pid'],sample['started'])==(first['pid'],first['started']),'monitor replaced')
        at=instant(sample['at'])
        cpu=sample['cpu']
        require(type(cpu) in (float,int) and math.isfinite(cpu) and cpu>=0,'invalid CPU')
        require(start<=at<=close and (prev is None or (prev[0]<at and prev[1]<=cpu)),'sample order')
        prev=at,cpu
    span=(prev[0]-instant(first['at'])).total_seconds()
    require(span>=9,'short CPU sampling')
    percent=100*(prev[1]-first['cpu'])/span
    require(0<=percent<50 and abs(percent-row['monitorCorePercent'])<.00051,'monitor CPU mismatch')
    return span,percent,(observed-close).total_seconds(),after


def collect(batch,partial):
    stage=batch.parent
    raw=(batch/'summary.json').read_bytes()
    state=json.loads(raw)
    if partial:
        require(state['status']=='running' and 'failure' not in state,'not a running snapshot')
    else:
        require(recheck(batch)==6*len(state['cycles']),'final audit')
    require(state['cycles'],'no completed cycle')
    require(len(state['preflight'])==2 and all(re.fullmatch('acceptance-[a-zA-Z0-9]{8}',n)
            for n in state['preflight']),'preflight identifiers')
    pre,baseline=audit(*(stage/n for n in state['preflight']))
    require(baseline==state['baseline'],'preflight changed')
    rows=[]
    for i,stored in enumerate(state['cycles'],1):
        group,record=audit(*(output_folder(stage,batch/f'{i:03}-{part}.log') for part in ('draw','restart')))
        require(record==stored,'cycle changed')
        rows.extend(group)
        validate(pre+rows,record,baseline)
    require(instant(state['start'])<=instant(rows[0]['startedAt']) and
            instant(rows[-1]['finishedAt'])<=instant(state['updated']),'batch bounds')
    if not partial:
        require(raw==(batch/'summary.json').read_bytes(),'changed final summary')
    return state,rows


def render(state,rows,partial):
    require(state['status']==('running' if partial else 'passed') and 'failure' not in state,'wrong report state')
    require(len(rows)==6*len(state['cycles'])>0,'incomplete cycles')
    title='阶段快照 · 八小时长测尚未验收' if partial else '八小时安装版循环审计通过'
    metrics=[measurements(r) for r in rows]
    text=[f'# 安装板助手 · {title}','',
          'Win10 · SOLIDWORKS 2021 SP5.1 · 已安装候选包','',
          f"记录截至 {instant(state['updated']).isoformat(timespec='seconds')}。只统计已归档整轮，排除前置六会话。",
          f"共 {len(rows)//6} 轮，{len(rows)} 次会话，复核 {len(rows)} 份单页 PDF。",
          f"宿主机记录经过 {state['elapsed']} 秒，首末 CAD 会话跨度 {duration(rows):.1f} 秒。",
          '各会话退出码均为零，退出观察结束时未记录错误报告、主进程或监控进程残留。','',
          '| 会话 | 次数 | 启动采样时长范围（秒） | 单核占用最高均值 | 最长关闭耗时（秒） | 最短退出后观察（秒） |',
          '|---|---:|---:|---:|---:|---:|']
    for mode in DRAW+RESTART:
        spans,cpu,close,after=zip(*(v for r,v in zip(rows,metrics) if r['mode']==mode))
        text.append(f'| {mode} | {len(cpu)} | {min(spans):.2f}–{max(spans):.2f} | {max(cpu):.3f}% | {max(close):.2f} | {min(after):.2f} |')
    text.extend(['','单核占用取同一 sldProcMon.exe 启动采样段累计 CPU 时间差除以时长，列出各次均值的最大值。采样不覆盖整个会话。关闭耗时从请求关闭算到观察到退出。',
                 '前四项显式卸载，后两项随宿主退出并验证默认 A4 模板保存和恢复。自动化结果不含工程师签核、实物试印和研发云。',
                 '',f"候选包 SHA-256 `{state['baseline']['package']}`",'',
                 '| 轮次 | 会话 | 运行编号 | 关闭耗时（秒） | 采样单核占用 |','|---:|---|---|---:|---:|'])
    for i,(r,(_,cpu,close,_)) in enumerate(zip(rows,metrics)):
        text.append(f"| {1+i//6} | {r['mode']} | `{r['runId']}` | {close:.2f} | {cpu:.3f}% |")
    return '\n'.join(text)+'\n'


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('batch',type=Path)
    parser.add_argument('--partial',action='store_true',help='Only completed cycles of a running batch')
    args=parser.parse_args()
    with redirect_stdout(sys.stderr):
        state,rows=collect(args.batch.resolve(),args.partial)
    print(render(state,rows,args.partial),end='')
