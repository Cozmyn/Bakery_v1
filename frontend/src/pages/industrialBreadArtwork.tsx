// Visual artwork adapted from Cozmyn/Industrial@ad36d902cceb8cec64d5aed76a8c32ab2d3b572a
// apps/web/src/features/live/BreadArtwork.tsx. No data, simulator or runtime logic imported.
import {memo} from 'react';

// Original top-down vector illustration. Coordinates are normalized to 100×200.
// Each loaf is scaled independently in both axes from its measured millimetres.
const body='M49 1 C66 0 81 8 90 23 C98 39 100 61 98 82 C97 105 100 125 96 151 C93 176 78 193 62 198 C47 203 32 198 20 188 C7 176 3 154 2 130 C0 107 3 86 2 65 C2 40 10 20 24 10 C31 4 41 1 49 1Z';
const score='M23 45 Q35 40 49 41 L61 40 Q68 39 77 44 L75 52 Q70 56 65 65 L57 78 L53 87 L46 99 L40 112 L34 123 L29 139 Q39 140 51 139 L63 138 Q71 139 77 143 L74 152 Q66 154 56 153 L45 155 L34 153 L23 155 Q17 151 20 142 L24 132 L32 116 L37 104 L45 90 L51 76 L60 59 L65 52 L50 54 L38 52 L23 55 Q18 51 23 45Z';
const hash=(value:string)=>{let n=2166136261;for(let i=0;i<value.length;i++)n=Math.imul(n^value.charCodeAt(i),16777619);return n>>>0;};
function random(seed:number){let n=seed;return()=>{n=(Math.imul(n,1664525)+1013904223)>>>0;return n/4294967296;};}

export function BreadDefinitions({prefix}:{prefix:string}){
  return <defs>
    <clipPath id={prefix+'-body'}><path d={body}/></clipPath>
    <clipPath id={prefix+'-score'}><path d={score}/></clipPath>
    <radialGradient id={prefix+'-dough'} cx="36%" cy="30%" r="80%">
      <stop stopColor="#f4e7ca"/><stop offset=".45" stopColor="#e1cda8"/><stop offset=".8" stopColor="#baa17f"/><stop offset="1" stopColor="#897255"/>
    </radialGradient>
    <radialGradient id={prefix+'-white'} cx="36%" cy="35%" r="74%">
      <stop offset="0" stopColor="#f4c278"/><stop offset=".35" stopColor="#d99a4e"/>
      <stop offset=".62" stopColor="#b77532"/><stop offset=".83" stopColor="#82451f"/><stop offset="1" stopColor="#4a2617"/>
    </radialGradient>
    <radialGradient id={prefix+'-french'} cx="34%" cy="32%" r="76%">
      <stop offset="0" stopColor="#f9ce87"/><stop offset=".34" stopColor="#e2a353"/>
      <stop offset=".64" stopColor="#bf7931"/><stop offset=".84" stopColor="#8b481c"/><stop offset="1" stopColor="#4e2715"/>
    </radialGradient>
    <radialGradient id={prefix+'-seed'} cx="38%" cy="32%" r="76%">
      <stop offset="0" stopColor="#c99a59"/><stop offset=".36" stopColor="#af793e"/>
      <stop offset=".64" stopColor="#92592a"/><stop offset=".86" stopColor="#673820"/><stop offset="1" stopColor="#402419"/>
    </radialGradient>
    <linearGradient id={prefix+'-crumb'} x1="0" y1="0" x2="1" y2=".85">
      <stop offset="0" stopColor="#a8612d"/><stop offset=".16" stopColor="#e4b46d"/>
      <stop offset=".37" stopColor="#f6ddb0"/><stop offset=".56" stopColor="#fff0c9"/>
      <stop offset=".77" stopColor="#dcad6d"/><stop offset="1" stopColor="#8f4e25"/>
    </linearGradient>
    <radialGradient id={prefix+'-flour'} cx="32%" cy="24%" r="70%">
      <stop offset="0" stopColor="#fff1d2" stopOpacity=".33"/><stop offset=".65" stopColor="#fff1d2" stopOpacity=".05"/><stop offset="1" stopColor="#fff1d2" stopOpacity="0"/>
    </radialGradient>
    <linearGradient id={prefix+'-edge'} x1="0" y1="0" x2="1" y2=".6">
      <stop offset="0" stopColor="#f3ce91"/><stop offset=".38" stopColor="#a15d2a"/><stop offset="1" stopColor="#48271a"/>
    </linearGradient>
  </defs>;
}

export const BreadArtwork=memo(function BreadArtwork({prefix,stage}:{prefix:string;stage:'dough'|'baked'}){
  // Identical illustrative artwork is reused for every measured piece. Surface
  // detail, colour and scoring are not observations from an industrial camera.
  if(stage==='dough') return <g aria-hidden="true" pointerEvents="none">
    <path d={body} transform="translate(2 5)" fill="#080b0f" opacity=".42"/>
    <path d={body} fill={'url(#'+prefix+'-dough)'} stroke="#a18b6e" strokeWidth="1.15"/>
    <path d="M17 29 Q7 53 9 92 T14 155 M27 17 Q38 8 58 9" fill="none" stroke="#fff5df" strokeWidth="2.1" opacity=".55" strokeLinecap="round"/>
  </g>;
  const rand=random(hash('illustrative-baked-loaf'));
  const variant='white' as string;
  const specks=Array.from({length:126},()=>({x:rand()*100,y:rand()*200,r:.25+rand()*1.25,opacity:.08+rand()*.28,light:rand()>.51}));
  const pores=Array.from({length:31},()=>({x:rand()*100,y:rand()*200,rx:.5+rand()*1.5,ry:.4+rand()*1.1,angle:rand()*180,opacity:.15+rand()*.35}));
  const seeds=variant==='seed'?Array.from({length:55},()=>({x:rand()*100,y:rand()*200,rx:1.2+rand()*1.3,ry:.55+rand()*.65,angle:rand()*180,palette:Math.floor(rand()*3)})):[];
  const crumbPores=Array.from({length:135},()=>({x:rand()*100,y:rand()*200,r:.25+rand()*.8,opacity:.1+rand()*.32}));
  const warm=rand()>.5;
  return <g aria-hidden="true" pointerEvents="none">
    <path d={body} transform="translate(2 5)" fill="#080b0f" opacity=".58"/>
    <path d={body} fill={'url(#'+prefix+'-'+variant+')'} stroke={'url(#'+prefix+'-edge)'} strokeWidth="1.15"/>
    <g clipPath={'url(#'+prefix+'-body)'}>
      <rect width="100" height="200" fill={warm?'#efaa43':'#63351d'} opacity=".035"/>
      <path d={body} fill={'url(#'+prefix+'-flour)'}/>
      <path d="M17 29 Q7 53 9 92 T14 155 M27 17 Q38 8 58 9 M17 163 Q25 181 43 190" fill="none" stroke="#f8d69d" strokeWidth="2.1" opacity=".24" strokeLinecap="round"/>
      <path d="M83 29 Q94 61 91 89 T91 145 Q85 176 69 189" fill="none" stroke="#522a17" strokeWidth="5.5" opacity=".23" strokeLinecap="round"/>
      {specks.map((s,i)=><circle key={i} cx={s.x} cy={s.y} r={s.r} fill={s.light?'#fff0c7':'#64351c'} opacity={s.opacity}/>)}
      {pores.map((p,i)=><g key={i} transform={'rotate('+p.angle+' '+p.x+' '+p.y+')'} opacity={p.opacity}><ellipse cx={p.x} cy={p.y} rx={p.rx+.35} ry={p.ry+.3} fill="#f3c68c"/><ellipse cx={p.x+.25} cy={p.y+.3} rx={p.rx} ry={p.ry} fill="#773d20"/></g>)}
      {seeds.map((s,i)=><g key={i} transform={'rotate('+s.angle+' '+s.x+' '+s.y+')'}><ellipse cx={s.x+.25} cy={s.y+.5} rx={s.rx+.2} ry={s.ry+.2} fill="#40291e" opacity=".65"/><ellipse cx={s.x} cy={s.y} rx={s.rx} ry={s.ry} fill={['#ead29a','#ba905a','#735338'][s.palette]} stroke="#f2d7a2" strokeOpacity=".32" strokeWidth=".2"/></g>)}
      {/* The Z is an opened scoring cut with an irregular baked lip, crumb and fissure, not a painted letter. */}
      <path d={score} transform="translate(1 1.8)" fill="#5b2b13" opacity=".7" stroke="#6b3518" strokeWidth="2.1" strokeLinejoin="round"/>
      <path d={score} fill={'url(#'+prefix+'-crumb)'} stroke="#e8bf82" strokeWidth="1.1" strokeLinejoin="round"/>
      <g clipPath={'url(#'+prefix+'-score)'}>
        {crumbPores.map((p,i)=><circle key={i} cx={p.x} cy={p.y} r={p.r} opacity={p.opacity} fill="#936034"/>)}
        <path d="M24 49 Q43 46 69 47 L68 52 L60 66 L55 79 L47 93 L43 104 L35 119 L29 134 L25 146 Q42 144 54 146 L71 146" fill="none" stroke="#95502a" strokeWidth="1.65" opacity=".52" strokeLinecap="round" strokeLinejoin="round"/>
        <path d="M24 47 Q40 44 60 45 L71 45 M64 58 L55 76 M48 90 L39 108 M31 126 L25 141 M25 149 L46 150 L70 148" fill="none" stroke="#fff4d7" strokeWidth="1.5" strokeLinecap="round" opacity=".76"/>
      </g>
    </g>
  </g>;
});
