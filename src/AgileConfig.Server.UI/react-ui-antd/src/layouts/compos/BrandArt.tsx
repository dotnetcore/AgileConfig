import React from 'react';
import logo from '../../assets/logo.svg';

const satellites = [
  { x: 150, y: 120, far: [[80, 80], [90, 170]] },
  { x: 420, y: 110, far: [[500, 70]] },
  { x: 430, y: 300, far: [[510, 330]] },
  { x: 160, y: 330, far: [[90, 380]] },
  { x: 280, y: 380, far: [[330, 430]] },
];

/** Node topology around the AgileConfig logo, drawn on the login brand panel. */
const BrandArt: React.FC<{ className?: string }> = ({ className }) => (
  <svg className={className} viewBox="0 0 560 460" fill="none" aria-hidden="true" focusable="false">
    <defs>
      <radialGradient id="agileconfig-brand-glow" cx="50%" cy="50%" r="50%">
        <stop offset="0" stopColor="#d3adf7" stopOpacity=".9" />
        <stop offset="1" stopColor="#d3adf7" stopOpacity="0" />
      </radialGradient>
    </defs>
    <circle cx="280" cy="220" r="150" stroke="rgba(255,255,255,.10)" />
    <circle cx="280" cy="220" r="95" stroke="rgba(255,255,255,.14)" />
    <g stroke="rgba(255,255,255,.35)" strokeWidth="1.2">
      {satellites.map(({ x, y }) => (
        <path key={`${x}-${y}`} d={`M280 220 L${x} ${y}`} />
      ))}
    </g>
    <g stroke="rgba(255,255,255,.18)" strokeDasharray="3 5">
      {satellites.flatMap(({ x, y, far }) =>
        far.map(([fx, fy]) => <path key={`${fx}-${fy}`} d={`M${x} ${y} L${fx} ${fy}`} />),
      )}
    </g>
    <circle cx="280" cy="220" r="70" fill="url(#agileconfig-brand-glow)" opacity=".5" />
    <rect x="236" y="176" width="88" height="88" rx="22" fill="#fff" fillOpacity=".96" stroke="rgba(255,255,255,.6)" />
    <image href={logo} x="248" y="190" width="64" height="59" />
    <g fill="rgba(255,255,255,.12)" stroke="rgba(255,255,255,.55)">
      {satellites.map(({ x, y }) => (
        <rect key={`${x}-${y}`} x={x - 22} y={y - 20} width="44" height="40" rx="10" />
      ))}
    </g>
    <g fill="#fff" opacity=".85">
      {satellites.flatMap(({ far }) => far.map(([fx, fy]) => <circle key={`${fx}-${fy}`} cx={fx} cy={fy} r="4" />))}
    </g>
    <g fill="#b7eb8f">
      {satellites.map(({ x, y }) => (
        <circle key={`${x}-${y}`} cx={x + 14} cy={y - 8} r="3" />
      ))}
    </g>
  </svg>
);

export default BrandArt;
