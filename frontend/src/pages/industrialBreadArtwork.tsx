// Artwork geometry adapted from Cozmyn/Industrial@ad36d902cceb8cec64d5aed76a8c32ab2d3b572a.
// Only SVG illustration; no Industrial API, simulator, tracking or data model.
import React from 'react'
import { measuredFootprint, type IndustrialPiece, type PointName } from './industrialPieceLayout'
const body='M49 1 C66 0 81 8 90 23 C98 39 100 61 98 82 C97 105 100 125 96 151 C93 176 78 193 62 198 C47 203 32 198 20 188 C7 176 3 154 2 130 C0 107 3 86 2 65 C2 40 10 20 24 10 C31 4 41 1 49 1Z'
const score='M23 45 Q35 40 49 41 L61 40 Q68 39 77 44 L75 52 Q70 56 65 65 L57 78 L53 87 L46 99 L40 112 L34 123 L29 139 Q39 140 51 139 L63 138 Q71 139 77 143 L74 152 Q66 154 56 153 L45 155 L34 153 L23 155 Q17 151 20 142 L24 132 L32 116 L37 104 L45 90 L51 76 L60 59 L65 52 L50 54 L38 52 L23 55 Q18 51 23 45Z'

export const BreadThumbnail=React.memo(function BreadThumbnail({prefix,point,piece,scale}:{prefix:string,point:PointName,piece:IndustrialPiece,scale:number}){
  const footprint=measuredFootprint(piece,scale)
  const baked=point==='P3'
  const palette=baked?['#edc080','#ba793d','#82431e']:point==='P2'?['#fff2d6','#e9d5af','#bba182']:['#f7ecd9','#e1cdb1','#baa386']
  return <svg className="pieceThumbnail" viewBox="0 0 160 80" aria-hidden="true" focusable="false">
    <defs>
      <radialGradient id={prefix+'-body'} cx="32%" cy="35%" r="80%">
        <stop stopColor={palette[0]}/><stop offset=".58" stopColor={palette[1]}/><stop offset="1" stopColor={palette[2]}/>
      </radialGradient>
      <clipPath id={prefix+'-crust'}><path d={body}/></clipPath>
      <clipPath id={prefix+'-score'}><path d={score}/></clipPath>
      <linearGradient id={prefix+'-crumb'} x1="0" x2="1" y1="0" y2="1">
        <stop stopColor="#b77332"/><stop offset=".42" stopColor="#ffedc5"/><stop offset=".68" stopColor="#f1d29a"/><stop offset="1" stopColor="#a96931"/>
      </linearGradient>
    </defs>
    {footprint ? <>
      <ellipse cx="80" cy={40+footprint.width*.34} rx={footprint.length*.46} ry={Math.min(7,footprint.width*.16)} fill="#70573f" opacity=".14"/>
      <g transform={`translate(${80-footprint.length/2} ${40-footprint.width/2}) scale(${footprint.length/200} ${footprint.width/100}) translate(200 0) rotate(90)`}>
        <path d={body} fill={`url(#${prefix}-body)`} stroke={baked?'#9a5d2f':'#b8a285'} strokeWidth="1.5"/>
        <path d="M17 29 Q7 53 9 92 T14 155 M27 17 Q38 8 58 9 M17 163 Q25 181 43 190" fill="none" stroke={baked?'#f8d69d':'#fff9ec'} strokeWidth="2" opacity=".38" strokeLinecap="round"/>
        {baked ? <>
          <g clipPath={`url(#${prefix}-crust)`}>
            {Array.from({length:72},(_,i)=><circle key={i} cx={(i*37.31)%100} cy={(i*53.71)%200} r={.6+(i%4)*.24} fill={i%3===0?'#ffe0a6':'#75431e'} opacity={.12+(i%5)*.045}/>)}
            <path d="M83 29 Q94 61 91 89 T91 145 Q85 176 69 189" fill="none" stroke="#63391d" strokeWidth="4" opacity=".21" strokeLinecap="round"/>
          </g>
          <path d={score} fill={`url(#${prefix}-crumb)`} stroke="#b37a44" strokeWidth="1.4" strokeLinejoin="round"/>
          <g clipPath={`url(#${prefix}-score)`}>{Array.from({length:32},(_,i)=><circle key={i} cx={(i*29.31)%100} cy={(i*47.73)%200} r=".9" fill="#986535" opacity=".33"/>)}</g>
          <path d="M24 49 Q43 46 69 47 L68 52 L60 66 L55 79 L47 93 L43 104 L35 119 L29 134 L25 146 Q42 144 54 146 L71 146" fill="none" stroke="#92542e" strokeWidth="1.6" opacity=".65"/>
          {[ [17,77],[83,90],[21,169],[74,169],[82,32],[17,124],[56,20],[61,181] ].map(([x,y],i)=><ellipse key={i} cx={x} cy={y} rx="1.7" ry="2.4" fill="#864822" opacity=".34"/>)}
        </>:null}
      </g>
    </>:<g><rect x="41" y="23" width="78" height="34" rx="14" fill="none" stroke="currentColor" strokeDasharray="4 4" opacity=".45"/><text x="80" y="44" textAnchor="middle" fill="currentColor" fontSize="11">No W / L</text></g>}
  </svg>
})
