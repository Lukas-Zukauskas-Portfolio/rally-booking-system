const shapes = {
  pin: '<path d="M20 10c0 5.5-8 12-8 12S4 15.5 4 10a8 8 0 1 1 16 0Z"/><circle cx="12" cy="10" r="2.7"/>',
  user: '<circle cx="12" cy="7" r="4"/><path d="M4 21v-2a6 6 0 0 1 6-6h4a6 6 0 0 1 6 6v2"/>',
  next: '<path d="m9 6 6 6-6 6"/>',
  prev: '<path d="m15 6-6 6 6 6"/>',
  down: '<path d="m6 9 6 6 6-6"/>',
  arrow: '<path d="M4 12h16m-6-6 6 6-6 6"/>',
  Tennis: '<circle cx="12" cy="12" r="9.5"/><path d="M3 9A9.9 9.9 0 0 1 15 21M9 3a9.9 9.9 0 0 0 12 12"/>',
  Padel: '<path d="M7 16C3 11 8 3 14 2a7 7 0 0 1 8 8c-1 6-9 11-14 7L4 22l-2-2Z"/><path d="m10 10 .01.01M13 7l.01.01M13 11l.01.01M16 10l.01.01M12 14l.01.01M16 7l.01.01" stroke-width="2.3"/>',
  Squash: '<ellipse cx="14.7" cy="8.7" rx="6" ry="8" transform="rotate(43 14.7 8.7)"/><path d="M9 11 7 17l6-2M7 17l-5 5m9-13 5 5m-2-9 5 5m-9 1 6-6m-3 9 6-6"/><circle cx="18.5" cy="20" r="1.7"/>',
  clock: '<circle cx="12" cy="12" r="9.5"/><path d="M12 6v6l4 2"/>',
  calendar: '<rect x="3" y="5" width="18" height="16" rx="3"/><path d="M7 3v4m10-4v4M3 10h18M7 14h1m4 0h1m4 0h.01M7 17h1m4 0h1"/>',
  close: '<path d="m6 6 12 12M18 6 6 18"/>',
  check: '<path d="m4 12 5 5L20 6"/>',
  filter: '<path d="M3 7h4m4 0h10M3 17h10m4 0h4"/><circle cx="9" cy="7" r="2"/><circle cx="15" cy="17" r="2"/>',
  logout: '<path d="M10 4H4v16h6m0-8h11m-5-5 5 5-5 5"/>',
  bolt: '<path d="M14 2 4 14h7l-1 8 10-12h-7Z"/>'
};

export function icon(name, size = 19) {
  return `<svg aria-hidden="true" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none"
    stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${shapes[name]}</svg>`;
}

export function courtArt(id) {
  const colors = ['#4a9f81','#df794e','#508bc1','#479ec6','#4aa6a0','#536fba','#cf9350','#d89568'];
  return `<svg aria-hidden="true" width="63" height="49" viewBox="0 0 70 54">
    <g transform="translate(1 23) matrix(.88 -.46 .88 .46 0 0)" stroke-linejoin="round">
      <rect y="4" width="44" height="32" fill="#173734" opacity=".16" rx="2"/>
      <rect width="44" height="32" rx="2" fill="${colors[id - 1]}"/>
      <g stroke="#fff" opacity=".96" fill="none" stroke-width="1.15">
        <path d="M4 4H40V28H4ZM4 7H40M4 25H40M12 7V25M32 7V25M12 16H32"/>
      </g>
    </g>
    <path d="M21.5 14V6l27 14v8Z" fill="#203e3a" opacity=".76"/>
    <path d="M21.5 14V5.6L48.5 20v8" fill="none" stroke="#26413c" stroke-width="1.5"/>
    <path d="M21 5.5 49 20" stroke="#fafefa" stroke-width="1.35"/>
    </svg>`;
}
