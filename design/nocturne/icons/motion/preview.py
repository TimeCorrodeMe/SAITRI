"""Generate the offline Nocturne gallery in a local output directory."""
import sys
from html import escape
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parent
GROUPS = {
    "画笔": {
        "one-stroke": "临时用一笔", "one-return": "抬笔返回", "one-eraser": "临时橡皮擦",
        "pen-tune": "手势校准", "pen-reach": "快划距离", "pen-steady": "轻按容错",
        "pen-side": "笔侧键", "pen-tap": "轻按", "pen-hold": "长按",
        "pen-flick": "快速划选", "orbit-size": "选笔环大小", "orbit-zone": "取消区",
        "orbit": "环形选笔", "orbit-pin": "固定画笔", "orbit-turn": "旋转起点",
        "brush-return": "换回上一支画笔",
        "ink-case": "我的画笔", "ink-library": "内置笔刷",
        "pack-portrait": "角色插画", "pack-practice": "基础练习",
        "ink-play": "动态演示", "ink-still": "静态样张",
        "pen-contact": "落笔试画", "mouse-contact": "鼠标试画",
        "brush": "画笔管理", "quick-picker": "快速选笔", "pick-brush": "使用画笔",
        "compare": "对比画笔", "eraser": "橡皮", "favorite": "收藏",
        "favorite-full": "已收藏", "manage": "编辑画笔", "folder-plus": "新建分组",
        "large-cards": "大卡片", "small-cards": "小卡片", "details": "查看详情",
    },
    "操作": {
        "work-kit": "工作方案", "live-key": "临时生效", "release": "版本更新",
        "key-exchange": "交换键位", "scheme-keys": "键位方案",
        "scheme-paint": "插画方案", "scheme-line": "线稿方案", "scheme-color": "上色方案",
        "search": "搜索", "filter": "筛选", "more": "更多", "add": "新增",
        "edit": "编辑", "delete": "删除", "save": "保存", "book": "手册",
        "keyboard": "快捷键", "folder": "文件夹", "layers": "素材库",
        "import": "导入", "export": "导出",
    },
    "导航": {
        "daylight": "切换至浅色",
        "quick-guide": "右侧速查", "expand": "打开主窗", "sidebar": "侧栏",
        "switch-app": "切换软件", "settings": "设置", "theme": "切换外观",
        "back": "返回", "next": "前进", "chevron-left": "上一页",
        "chevron-right": "下一页", "chevron-down": "展开选项", "minimize": "最小化",
        "maximize": "最大化", "restore": "还原窗口", "close": "关闭",
    },
    "实测": {
        "sample-host": "宿主实测", "sample-local": "本地模拟", "study-tip": "用笔提示",
        "pause": "暂停", "ink-tempo": "回放速度", "pick-ink": "选中画笔",
        "ink-split": "滑动对照", "ink-focus": "查看局部", "zoom-in": "放大样张", "zoom-out": "缩小样张",
        "panel-sample": "面板取样", "canvas-trial": "画布试笔", "measure-batch": "批量实测",
        "pressure": "压感曲线", "play": "播放", "replay": "重播", "stop": "停止",
        "sync": "同步", "undo": "撤销",
    },
    "统计": {"stats": "使用统计", "calendar": "日历", "clock": "最近使用", "activity": "活动趋势"},
}


def load_icons():
    icons = {}
    for name in ("Actions", "Navigation", "Tools", "Orbit", "Pen", "Stroke"):
        for symbol in ET.parse(ROOT / (name + ".svg")).getroot():
            key = symbol.attrib["id"]
            if key in icons:
                raise ValueError("重复图标 " + key)
            paths = []
            for path in symbol:
                attrs = dict(path.attrib)
                attrs.setdefault("fill-rule", "evenodd")
                if "data-alpha" in attrs:
                    attrs["opacity"] = attrs["data-alpha"].split()[0]
                props = " ".join(f'{k}="{escape(v)}"' for k, v in attrs.items())
                paths.append(f'<path {props}/>')
            icons[key] = '<svg viewBox="0 0 24 24" aria-hidden="true">' + "".join(paths) + '</svg>'
    diff = set(icons).symmetric_difference(k for group in GROUPS.values() for k in group)
    if diff:
        raise ValueError("检查图标目录 " + ", ".join(sorted(diff)))
    return icons


def build(folder):
    icons = load_icons()
    sections = []
    for group, entries in GROUPS.items():
        tiles = "".join(
            f'<button class="tile" data-id="{key}" title="{label} · {key}" aria-pressed="false">'
            f'{icons[key]}<span>{label}</span></button>\n'
            for key, label in entries.items()
        )
        sections.append(f'<section data-group="{group}"><h2>{group}<small>{len(entries):02}</small></h2>'
                        f'<div class="tiles">{tiles}</div></section>')
    filters = "".join(f'<button aria-pressed="false">{name}</button>' for name in GROUPS)
    page = PAGE.replace("@sections", "\n".join(sections)).replace("@filters", filters)
    for key in ("theme", "search", "play", "stop", "replay", "undo"):
        page = page.replace("@" + key, icons[key])
    folder.mkdir(parents=True,exist_ok=True)
    out = folder / "Index.html"
    out.write_text(page, encoding="utf-8")
    print(f"{len(icons)} icons  {out}")


PAGE = r'''<!doctype html>
<html lang="zh-CN" data-theme="dark" data-size="24">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>夜绽 · SAITRI 动效图标</title>
<style>
*{box-sizing:border-box}
:root{color-scheme:dark;--bg:#141c30;--bar:#141c30f2;--surface:#1a253b;--elev:#202e45;--ink:#e8efef;--quiet:#aebfd4;--line:#2d3b53;--mint:#c3eceb;--soft:#263e51;--mark:#87c5c7;--guide:#c3eceb16;--veil:#a6eeec11;--s:24px;--top:80px;font:14px/1.5 "Segoe UI","Microsoft YaHei UI","PingFang SC",sans-serif}
:root[data-theme=light]{color-scheme:light;--bg:#fafbfb;--bar:#fafbfbf2;--surface:#fff;--elev:#f0f5f6;--ink:#1d303b;--quiet:#4a626d;--line:#dce7e8;--mint:#266668;--soft:#e1f3f1;--mark:#3d8385;--guide:#26666818;--veil:#57adad13}
:root[data-size="16"]{--s:16px}
:root[data-size="48"]{--s:48px}
body,h1,h2,p{margin:0}
body{background:var(--bg);color:var(--ink)}
button,input{font:inherit;color:inherit}
button{appearance:none;border:0;cursor:pointer;background:none;display:inline-flex;align-items:center;justify-content:center;padding:0;border-radius:8px;gap:8px;transition:background-color .14s,color .14s,box-shadow .14s,transform .14s}
button:hover{background:var(--elev);color:var(--mint)}
button:active{transform:scale(.97)}
:focus-visible{outline:2px solid var(--mark);outline-offset:3px}
[hidden]{display:none!important}
svg{display:block;width:18px;height:18px;flex:none}
.wrap{width:min(1352px,94%);margin-inline:auto}
header{position:sticky;top:0;z-index:3;background:var(--bar);backdrop-filter:blur(18px);border-bottom:1px solid var(--line)}
.top,.brand,.transport,.tools,.sizes,.filters,nav,.search,.meta,.frames{display:flex;align-items:center}
.top{min-height:var(--top);justify-content:space-between;gap:16px}
.brand{white-space:nowrap;gap:12px}
.brand svg{width:35px;height:35px;color:var(--mint)}
.brand b{letter-spacing:.19em;font-size:17px;font-weight:600}
h1{font-size:15px;font-weight:500;letter-spacing:.06em;border-left:1px solid var(--line);padding-left:15px;color:var(--quiet)}
.transport{gap:14px;width:min(38%,445px)}
#play{background:var(--mint);color:var(--bg);padding:0 14px;height:36px;font-size:13px;font-weight:600;white-space:nowrap}
#play:hover{filter:brightness(1.08)}
#play svg{width:16px;height:16px}
#time{width:100%;min-width:36px;height:5px;border-radius:6px;margin:0;background:linear-gradient(to right,var(--mark) var(--pos,0%),var(--line) var(--pos,0%));appearance:none;cursor:pointer}
#time::-webkit-slider-thumb{appearance:none;background:var(--mint);width:13px;height:13px;border-radius:50%;box-shadow:0 0 0 4px var(--veil)}
#time::-moz-range-thumb{background:var(--mint);width:13px;height:13px;border:0;border-radius:50%}
output,.code,small,.frames span{font:12px/1.5 Consolas,monospace;color:var(--quiet);white-space:nowrap}
output{min-width:43px;text-align:right}
.square{width:34px;height:34px;flex:none;color:var(--quiet)}
.tools{gap:16px}
.sizes{padding:3px;border:1px solid var(--line);border-radius:10px;gap:3px}
.sizes button{padding:0 10px;height:28px;font-size:13px;white-space:nowrap}
.sizes button[aria-pressed=true],nav button[aria-pressed=true]{color:var(--mint);background:var(--soft)}
main{display:grid;grid-template-columns:minmax(0,1fr) clamp(260px,24vw,320px);gap:clamp(24px,3.5vw,54px);align-items:start;padding:30px 0 52px}
.filters{justify-content:space-between;gap:12px;flex-wrap:wrap}
nav{gap:4px}
nav button{height:34px;padding:0 13px;color:var(--quiet);font-size:14px;white-space:nowrap}
.search{height:34px;width:min(195px,100%);border-radius:8px;padding:0 10px;gap:8px;color:var(--quiet);border:1px solid var(--line)}
.search:focus-within{border-color:var(--mark)}
.search svg{width:16px;height:16px}
.search input{border:none;background:none;width:100%;min-width:0;font-size:13px;padding:0;outline:none;color:var(--ink)}
.search input::placeholder{color:var(--quiet)}
section{margin-top:29px}
h2{display:flex;align-items:center;gap:11px;font-size:15px;font-weight:600;margin-bottom:12px;letter-spacing:.03em}
h2::after{content:"";height:1px;background:var(--line);flex:1}
small{font-size:11px}
.tiles{display:grid;grid-template-columns:repeat(auto-fill,minmax(102px,1fr));gap:8px}
.tile{background:var(--surface);height:max(92px,calc(var(--s) + 62px));color:var(--mint);font-size:12px;flex-direction:column;gap:12px;border-radius:11px;scroll-margin-top:calc(var(--top) + 20px)}
.tile>svg{width:var(--s);height:var(--s)}
.tile span{color:var(--quiet)}
.tile[aria-pressed=true]{background:var(--soft);box-shadow:inset 0 0 0 1px var(--mark)}
.tile:is(:hover,[aria-pressed=true]) span{color:var(--ink)}
#empty{text-align:center;color:var(--quiet);padding:64px 0}
aside{position:sticky;top:calc(var(--top) + 30px);border:1px solid var(--line);background:var(--surface);border-radius:18px;overflow:hidden}
#stage{position:relative;width:100%;aspect-ratio:1.13;color:var(--mint);cursor:pointer;background:radial-gradient(circle,var(--veil),transparent 74%);border-radius:0}
#stage::before{content:"";position:absolute;inset:0;background-image:linear-gradient(var(--guide) 1px,transparent 1px),linear-gradient(90deg,var(--guide) 1px,transparent 1px);background-size:24px 24px;background-position:50% 50%;mask-image:radial-gradient(ellipse,#000 24%,transparent 75%)}
#stage::after{content:"";position:absolute;inset:14% 18%;background:linear-gradient(var(--mark),var(--mark)) left top/12px 1px,linear-gradient(var(--mark),var(--mark)) left top/1px 12px,linear-gradient(var(--mark),var(--mark)) right bottom/12px 1px,linear-gradient(var(--mark),var(--mark)) right bottom/1px 12px;background-repeat:no-repeat;opacity:.6}
#stage>svg{position:relative;width:43%;height:auto}
#stage:focus-visible{outline-offset:-4px}
.meta{gap:14px;padding:16px 18px 19px;border-top:1px solid var(--line)}
.meta strong{font-weight:600;font-size:16px}
.code{display:block;margin-top:3px}
#solo{margin-left:auto;background:var(--soft);color:var(--mint)}
.frames{padding:0 12px 13px;gap:6px}
.frames button{display:flex;flex:1;flex-direction:column;gap:8px;padding:12px 0 8px;color:var(--mint);background:var(--bg)}
.frames button:hover{background:var(--soft)}
.frames svg{width:36px;height:36px}
.frames span{font-size:11px}
@media(max-width:1100px){
  .tiles{grid-template-columns:repeat(auto-fill,minmax(89px,1fr))}
  .tools{gap:7px}.transport{gap:9px}
  nav button{padding:0 10px}
  .brand b{display:none}
  h1{border:0;padding:0;color:var(--ink)}
}
@media(max-width:920px){
  :root{--top:108px}
  .top{display:grid;grid-template-columns:1fr auto;gap:10px;padding:12px 0}
  .transport{grid-area:2/1/3/3;width:100%;gap:12px}
  .brand b{display:inline}
  main{display:flex;flex-direction:column;gap:20px;padding-top:15px}
  .library{width:100%}
  aside{order:-1;display:flex;align-items:center;width:100%;z-index:2;top:calc(var(--top) + 1px);border-radius:12px}
  #stage{width:132px;height:112px;flex:none}
  #stage>svg{width:64px}
  .meta{border:0;flex:1;padding:10px}
  .frames{padding:8px;width:45%}
  .tile{scroll-margin-top:240px}
}
@media(max-width:590px){
  .brand b{display:none}
  .brand{gap:6px}
  .brand svg{width:25px;height:25px}
  h1{font-size:13px}
  .sizes button{padding:0 7px}
  .tools{gap:2px}
  aside{width:100%}
  #stage{width:84px;height:80px}
  #stage>svg{width:46px}
  #stage::after{inset:10%}
  .meta{gap:6px;padding:8px;min-width:0}
  .meta strong{font-size:14px}
  .code{font-size:11px}
  .frames{display:none}
  .filters{gap:8px}
  .search{width:100%}
  nav{width:100%;justify-content:space-between;gap:0}
  nav button{padding:0 8px}
  .tiles{grid-template-columns:repeat(auto-fill,minmax(78px,1fr));gap:6px}
  section{margin-top:20px}
}
</style>
</head>
<body>
<header><div class="wrap top">
  <div class="brand">
    <svg aria-hidden="true" fill="currentColor" viewBox="0 0 40 40">
      <path d="M20 1Q21 5 25 10Q25 14 20 21Q15 14 15 10Q19 5 20 1ZM2 8Q13 11 17.7 24Q15 21 8 17Q15 23 16 27Q6 26 2 8ZM38 8Q27 11 22.3 24Q25 21 32 17Q25 23 24 27Q34 26 38 8ZM2 28Q11 27 16 29Q7 34 2 28ZM38 28Q29 27 24 29Q33 34 38 28ZM20 26L23.5 30Q21 33 20 39Q19 33 16.5 30Z"/>
    </svg>
    <b>SAITRI</b><h1>夜绽 · 动效图标</h1>
  </div>
  <div class="transport">
    <button id="play"><span>@play</span><span hidden>@stop</span><span>播放全套</span></button>
    <input type="range" id="time" min="0" max="220" value="0" aria-label="全套动效进度，毫秒">
    <output for="time">0 ms</output>
    <button id="reset" class="square" title="回到起点" aria-label="回到起点">@undo</button>
  </div>
  <div class="tools">
    <div class="sizes" role="group" aria-label="图标尺寸">
      <button aria-pressed="false">16 px</button><button aria-pressed="true">24 px</button>
      <button aria-pressed="false">48 px</button>
    </div>
    <button id="theme" class="square" aria-label="浅色模式" aria-pressed="false" title="切换外观">@theme</button>
  </div>
</div></header>
<main class="wrap">
  <div class="library">
    <div class="filters">
      <nav aria-label="图标分组"><button aria-pressed="true">全部</button>@filters</nav>
      <label class="search">@search<input type="search" placeholder="搜索图标" aria-label="搜索图标" autocomplete="off"></label>
    </div>
    @sections
    <p id="empty" hidden>没有匹配的图标</p>
  </div>
  <aside aria-label="放大预览">
    <button id="stage" aria-label="预览动效" title="重播此图标"></button>
    <div class="meta">
      <div aria-live="polite"><strong></strong><span class="code"></span></div>
      <button id="solo" class="square" title="重播此图标" aria-label="重播此图标">@replay</button>
    </div>
    <div class="frames" role="group" aria-label="全套动效关键帧"></div>
  </aside>
</main>
<script>
"use strict";
const $ = s => document.querySelector(s), all = s => [...document.querySelectorAll(s)];
const root=document.documentElement, time=$('#time'), play=$('#play'), stage=$('#stage');
const ENTER=220, LEAVE=180, HOLD=440;
const clamp=x=>Math.max(0,Math.min(1,x));
const pressed=(el,value)=>el.setAttribute('aria-pressed',String(value));
const numbers=s=>s.trim().split(/\s+/).map(Number);

function layers(svg){
  return [...svg.querySelectorAll('path')].map(path=>{
    const [dx=0,dy=0,angle=0,cx=12,cy=12,sx=1,sy=1]=numbers(path.dataset.move||'0 0');
    const [lo,hi]=numbers(path.dataset.alpha||'1 1'), delay=Number(path.dataset.delay||0);
    const width=Number(path.getAttribute('stroke-width'));
    return {path,width,draw(t){
      const u=clamp((t-delay)/(1-delay)), k=u*u*(3-2*u);
      if(lo!==hi) path.setAttribute('opacity',lo+(hi-lo)*k);
      if(!path.dataset.move) return;
      // SVG evaluates the rightmost transform first.
      path.setAttribute('transform','translate('+(cx+dx*k)+' '+(cy+dy*k)+') rotate('+
        (angle*k)+') scale('+(1+(sx-1)*k)+' '+(1+(sy-1)*k)+') translate('+(-cx)+' '+(-cy)+')');
    }};
  });
}
const icons=all('.tile').map(button=>({
  button, id:button.dataset.id, label:button.textContent.trim(),
  layers:layers(button.firstElementChild), t:0, over:false, focus:false, once:null
}));
let selected, detail=[], stageOver=false, base=0, playing=null, frame=0, previous=0;
function draw(icon,t){
  if(icon.t===t) return;
  icon.t=t;
  for(const layer of icon.layers) layer.draw(t);
  if(icon===selected) for(const layer of detail) layer.draw(t);
}
function sample(icon,container,t){
  const svg=icon.button.firstElementChild.cloneNode(true);
  container.prepend(svg);
  const paths=layers(svg);
  for(let i=0;i<paths.length;i++){
    const w=icon.layers[i].width;
    if(w) paths[i].path.setAttribute('stroke-width',w);
    paths[i].draw(t);
  }
  return paths;
}
function select(icon){
  if(selected===icon) return;
  if(selected) pressed(selected.button,false);
  selected=icon;
  pressed(icon.button,true);
  $('.meta strong').textContent=icon.label;
  $('.code').textContent=icon.id;
  stage.replaceChildren();
  detail=sample(icon,stage,icon.t);
  const frames=$('.frames');
  frames.replaceChildren();
  for(const ms of [0,110,220]){
    const b=document.createElement('button'), label=document.createElement('span');
    b.title='全套定位至 '+ms+' ms';
    label.textContent=ms+' ms';
    b.append(label);
    sample(icon,b,ms/ENTER);
    b.onclick=()=>seek(ms/ENTER);
    frames.append(b);
  }
}
function readout(t){
  time.value=Math.round(t*ENTER);
  time.style.setProperty('--pos',(t*100)+'%');
  $('output').value=time.value+' ms';
}
function setPlaying(start){
  playing=start;
  play.children[0].hidden=start!==null;
  play.children[1].hidden=start===null;
  play.children[2].textContent=start===null?'播放全套':'停止播放';
}
function seek(t){
  cancelAnimationFrame(frame);
  frame=0;
  setPlaying(null);
  base=t;
  readout(t);
  for(const icon of icons){icon.once=null;draw(icon,t)}
}
function animate(){
  if(frame) return;
  previous=performance.now();
  frame=requestAnimationFrame(tick);
}
function tick(now){
  const dt=Math.max(0,now-previous);
  previous=now;
  let moving=false;
  if(playing!==null){
    const elapsed=Math.max(0,now-playing);
    base=Math.min(1,elapsed/ENTER,Math.max(0,1-(elapsed-ENTER-HOLD)/LEAVE));
    readout(base);
    for(const icon of icons) draw(icon,base);
    if(elapsed>=ENTER+HOLD+LEAVE) setPlaying(null);
    moving=true;
  }else{
    for(const icon of icons){
      if(icon.once!==null && now<icon.once+ENTER+HOLD){
        draw(icon,clamp((now-icon.once)/ENTER));
        moving=true;
        continue;
      }
      icon.once=null;
      const hot=icon.over||icon.focus||(icon===selected&&stageOver);
      const goal=hot?1:base;
      const t=icon.t<goal?Math.min(goal,icon.t+dt/ENTER):Math.max(goal,icon.t-dt/LEAVE);
      draw(icon,t);
      moving=moving||t!==goal;
    }
  }
  frame=moving?requestAnimationFrame(tick):0;
}
function replay(icon){
  if(playing!==null) seek(0);
  select(icon);
  draw(icon,0);
  icon.once=performance.now();
  animate();
}
for(const icon of icons){
  const b=icon.button;
  b.onpointerenter=e=>{if(e.pointerType!=='touch'){icon.over=true;animate()}};
  b.onpointerleave=()=>{icon.over=false;animate()};
  b.onfocus=()=>{icon.focus=b.matches(':focus-visible');animate()};
  b.onblur=()=>{icon.focus=false;animate()};
  b.onclick=()=>replay(icon);
}
stage.onpointerenter=e=>{if(e.pointerType!=='touch'){stageOver=true;animate()}};
stage.onpointerleave=()=>{stageOver=false;animate()};
stage.onclick=$('#solo').onclick=()=>replay(selected);
time.oninput=()=>seek(Number(time.value)/ENTER);
$('#reset').onclick=()=>seek(0);
play.onclick=()=>{
  const start=playing===null;
  seek(0);
  if(start){setPlaying(performance.now());animate()}
};
$('#theme').onclick=e=>{
  const light=root.dataset.theme!=='light';
  root.dataset.theme=light?'light':'dark';
  pressed(e.currentTarget,light);
};
for(const button of all('.sizes button')) button.onclick=()=>{
  for(const b of all('.sizes button')) pressed(b,b===button);
  const size=parseInt(button.textContent,10);
  root.dataset.size=size;
  for(const icon of icons) for(const {path,width} of icon.layers){
    if(width) path.setAttribute('stroke-width',width*(size===16?1.14:1));
  }
};
function filter(){
  const group=$('nav [aria-pressed=true]').textContent;
  const term=$('.search input').value.trim().toLowerCase();
  for(const icon of icons){
    const match=group==='全部'||icon.button.closest('section').dataset.group===group;
    icon.button.hidden=!match||!(icon.id+' '+icon.label).includes(term);
    if(icon.button.hidden) icon.over=false;
  }
  for(const section of all('section')){
    const n=section.querySelectorAll('.tile:not([hidden])').length;
    section.hidden=!n;
    section.querySelector('small').textContent=String(n).padStart(2,'0');
  }
  const first=icons.find(i=>!i.button.hidden);
  $('#empty').hidden=!!first;
  if(first&&selected.button.hidden) select(first);
  animate();
}
for(const button of all('nav button')) button.onclick=()=>{
  for(const b of all('nav button')) pressed(b,b===button);
  filter();
};
$('.search input').oninput=filter;
select(icons[0]);
</script>
</body>
</html>'''

if __name__ == "__main__":
    build(Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT)
