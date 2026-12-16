import { main, state, escapeText, show, formatDate, range, dateInput, selectControl, sports, api } from './common.js';
import { icon, courtArt } from './icons.js';

let mine = [], daily = [];
export const lookup = id => [...daily, ...mine].find(b => b.id === id);

export function login(register = false) {
  show(register ? 'Join Rally' : 'Sign in', `
    <form id="${register?'register':'login'}">
      ${register ? '<label for="name">Your name</label><input required minlength="2" maxlength="60" name="name" id="name" autocomplete="name">' : ''}
      <label for="email">Email</label>
      <input type="email" name="email" required id="email" autocomplete="email" maxlength="200">
      <label for="password">Password</label>
      <input name="password" type="password" required id="password" maxlength="128"
        autocomplete="${register?'new':'current'}-password" ${register?'minlength="10" placeholder="At least 10 characters"':''}>
      <button class="primary full">${register?'Create account':'Sign in'} ${icon('arrow')}</button>
    </form>
    <button class="text full" data-action="${register?'login':'register'}">
      ${register?'Already a member? Sign in':'New here? Create an account'}</button>
    ${state.session.demo ? `<div class="demo"><p>Try the local demo</p>
        <div class="fields"><button data-action="demo" data-id="player">Player demo</button>
        <button data-action="demo" data-id="admin">Admin demo</button></div></div>`:''}`);
}

export function profile() {
  const user = state.session.user;
  show(escapeText(user.name), `<p>${escapeText(user.email)}</p><p>${user.admin?'Club administrator':'Club member'}</p>
    <button class="primary full" data-action="mine">My bookings</button>
    <button class="text full" data-action="logout">${icon('logout')} Sign out</button>`);
}

export function clubInfo() {
  main.innerHTML = `<section class="hero"><h1>Club info</h1><div class="location">${icon('pin')} Fjord Racquet Club <i></i> Oslo, Norway</div></section>
    <div class="grid details">
    <article class="panel"><h2>${icon('clock')} Opening hours</h2>
      <p>Daily from 07:00 to 22:00, Oslo time. Choose a start time on the hour or half-hour, up to 27 days ahead.</p></article>
    <article class="panel"><h2>${icon('calendar')} Change of plans?</h2>
      <p>Cancel or move your session before it starts in My bookings. To change courts or session length, make a new reservation.</p></article>
    <article class="panel"><h2>${icon('Tennis')} At the club</h2>
      <p>All courts are indoors. Bring clean indoor shoes and your booking reference. Pay at reception. Staff handle any refunds.</p></article></div>
    <h2>Hourly rates</h2><section class="panel rates">
    ${state.courts.map(c => `<div class="row"><b>${icon(c.sport)}${c.sport} · ${c.name}</b><span>${c.surface} · ${c.hourlyPrice} kr</span></div>`).join('')}</section>
    <p>Fjord Racquet Club is a fictional venue. Reservations here are for demonstration only.</p>`;
}

function playerActions(b) {
  if (b.status === 'Cancelled') return '';
  const payment = !state.session.stripeEnabled ? '' : b.payment === 'Pay at club' ?
    `<button data-action="pay" data-id="${b.id}">Pay online (test)</button>` :
    b.payment === 'Checkout open' ? `<button data-action="pay" data-id="${b.id}">Resume test payment</button>
      <button data-action="abandon" data-id="${b.id}">Close checkout</button>` : '';
  return `${payment}${b.status === 'Upcoming' ? `
    <a class="button" href="/api/bookings/${b.id}/calendar">${icon('calendar',16)} Calendar</a>
    <button data-action="move" data-id="${b.id}">Reschedule</button>
    <button class="danger" data-action="cancel" data-id="${b.id}">Cancel</button>`:''}`;
}

export async function bookings() {
  if (!state.session.user) {
    main.innerHTML = `<section class="empty panel">${icon('calendar',34)}<h2>My bookings</h2>
      <p>Sign in to view your reservations, move a session or cancel.</p><button class="primary" data-action="login">Sign in</button></section>`;
    return;
  }
  const data = await api('/bookings');
  if (location.hash !== '#mine') return;
  daily = [];
  mine = data;
  const rows = data.filter(b => state.tab === 'Upcoming' ? ['Upcoming','In play'].includes(b.status) :
    ['Completed','Cancelled'].includes(b.status));
  if (state.tab === 'History') rows.reverse();
  main.innerHTML = `<div class="row page-title"><h1>My bookings</h1><a class="primary" href="#book">Book a court</a></div>
    <div class="sports tabs">${['Upcoming','History'].map(tab => `<button aria-pressed="${state.tab === tab}" data-action="tab" data-id="${tab}">${tab}</button>`).join('')}</div>
    ${rows.map(b => `<article class="panel reservation">
      <div class="row"><strong>${formatDate(b.date,{weekday:'short',day:'numeric',month:'short',year:'numeric'})} · ${range(b)}</strong>
        <span class="badge ${b.status === 'Cancelled'?'grey':''}">${b.status}</span></div>
      <div class="row"><div class="court-header">${courtArt(b.courtId)}
        <div><h3>${b.sport} · ${b.court}</h3><p>${b.duration} min · #${b.reference}</p></div></div>
        <div class="price"><strong>${b.amount} kr</strong><p>${b.payment}</p></div></div>
      <div class="actions">${playerActions(b)}</div>
    </article>`).join('') || `<div class="empty panel">${icon('calendar',32)}<h2>${state.tab === 'Upcoming'?'No upcoming sessions':'No previous sessions'}</h2>
      <p>${state.tab === 'Upcoming'?'Choose a court to get started.':'Completed and cancelled sessions will appear here.'}</p>
      <a class="primary" href="#book">Browse courts ${icon('arrow')}</a></div>`}`;
}

function adminActions(b) {
  const settle = b.payment === 'Refund due' ? 'Record refund' : b.payment === 'Pay at club' ? 'Record payment' : null;
  return `${settle ? `<button data-action="settle" data-id="${b.id}">${settle}</button>`:''}
    ${b.status === 'Upcoming' || (b.block && b.status === 'In play') ?
      `<button class="danger" data-action="cancel" data-id="${b.id}">${b.block?'Release':'Cancel'}</button>`:''}`;
}

export async function dashboard() {
  const date = state.adminDay;
  const report = await api('/admin/day?date=' + date);
  if (location.hash !== '#admin' || date !== state.adminDay) return;
  mine = [];
  daily = report.rows.map(item => item.booking);
  const stats = [['Bookings',report.count],['Court use', report.utilization + '%'],
    ['Booking value',report.value + ' kr'],['Collected',report.paid + ' kr']];
  main.innerHTML = `<div class="row page-title"><h1>Club dashboard</h1>
    ${dateInput('admin-date',date,false)}</div>
    <div class="metrics">${stats.map(([title,value]) => `<div class="panel"><p>${title}</p><h2>${value}</h2></div>`).join('')}</div>
    <div class="row section-title"><h2>Daily schedule</h2>
    ${selectControl('admin-sport', ['All sports',...sports],state.adminSport,'Sport filter','filter')}</div>
    <p>To close a court for maintenance, select a free time under <a href="#book">Book a court</a> and choose “Block for maintenance instead”.</p>
    <div class="panel report">
    ${report.rows.filter(({booking:b}) => state.adminSport === 'All sports' || state.adminSport === b.sport)
      .map(({booking:b,name}) => `<div class="record">
        <div><strong>${range(b)}</strong><p>${b.court} · ${b.sport}</p></div>
        <div><strong>${b.block ? 'Maintenance':escapeText(name)}</strong><p>${b.status} · #${b.reference}</p></div>
        <div><strong>${b.amount} kr</strong><p>${b.payment}</p></div>
        <div class="actions">${adminActions(b)}</div></div>`).join('') || '<p>No bookings for this selection.</p>'}
    </div>`;
}
