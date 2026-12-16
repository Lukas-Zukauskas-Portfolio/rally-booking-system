import { $, main, state, formatDate, addDays, lastDay, api, time, selectControl, dateInput,
  durationOptions, periodOf, periodOptions, sports, show, summary } from './common.js';
import { icon, courtArt } from './icons.js';

let results = [], suggestions = [], requestId = 0;
export function schedule() {
  const s = state;
  main.innerHTML = `
    <section class="hero"><h1>Book a court</h1>
      <div class="location">${icon('pin',18)} Fjord Racquet Club <i></i> Oslo, Norway</div>
      <button class="lime" data-action="match">${icon('bolt',17)} Find a time</button>
    </section>
    ${s.moving ? `<div class="banner">Moving ${s.moving.court} · Choose a new start time.
       <button class="text" data-action="stop-move">Keep original</button></div>` : ''}
    <section aria-label="Booking options">
      <div class="row toolbar">
        <div class="sports" role="group" aria-label="Choose sport">
        ${sports.map(name => `<button data-action="sport" data-id="${name}" aria-pressed="${s.sport === name}"
          ${s.moving && s.sport !== name ? 'disabled':''}>${icon(name,21)}${name}</button>`).join('')}
        </div>
        <div class="controls">${selectControl('duration', durationOptions(), s.duration, 'Duration', 'clock')}
          ${dateInput('date', s.date)}</div>
      </div>
      <div class="week" aria-label="Choose day">
        <button class="icon" data-action="prev" aria-label="Previous week" ${s.firstDay <= s.session.today?'disabled':''}>${icon('prev')}</button>
        ${Array.from({length:7}, (_,index) => {
          const day = addDays(s.firstDay,index);
          return `<button class="day" data-action="day" data-id="${day}" aria-pressed="${day === s.date}"
            aria-label="${formatDate(day)}">${day === s.session.today?'Today':formatDate(day,{weekday:'short'})}
            <b>${Number(day.slice(-2))}</b></button>`;
        }).join('')}
        <button class="icon" data-action="next" aria-label="Next week" ${addDays(s.firstDay,7) > lastDay() ? 'disabled':''}>${icon('next')}</button>
      </div>
    </section>
    <section aria-label="Courts">
      <div class="row section-title">
        <h2>Court availability</h2>
        <div class="controls">
          <div class="legend"><span>Available</span><span>Booked</span></div>
          ${selectControl('period', periodOptions, s.period, 'Time of day', 'filter')}
        </div>
      </div>
      <div id="results" aria-live="polite">Checking availability…</div>
    </section>`;
  if (s.moving) {
    $('#duration').disabled = true;
    $('[data-action="match"]').hidden = true;
  }
  return refresh();
}

export async function refresh() {
  if (!$('#results')) return;
  const serial = ++requestId;
  const {sport, date, duration, moving} = state;
  const query = new URLSearchParams({sport, date, duration});
  if (moving) query.set('moving', moving.id);
  const rows = await api('/availability?' + query);
  if (serial !== requestId || !$('#results')) return;
  results = moving ? rows.filter(row => row.court.id === moving.courtId) : rows;
  paintSlots();
}

export function paintSlots() {
  const s = state;
  let canBook = false;
  const cards = results.map(({court, price, times}) => {
    const filtered = times.filter(t => s.period === 'All times' || s.period === periodOf(t.start));
    if (!filtered.length) return '';
    return `<article class="court panel">
      <div class="court-header">${courtArt(court.id)}<div><h3>${court.name}</h3><p>Indoor · ${court.surface}</p></div>
        <div class="price"><strong>${price} kr</strong><p>${s.duration} min</p></div>
      </div>
      <div class="slots">${filtered.map(t => {
        const original = s.moving?.date === s.date && s.moving?.start === t.start;
        if (t.available && !original) canBook = true;
        return `<button data-action="slot" data-id="${court.id}-${t.start}"
          aria-label="${court.name} at ${time(t.start)}${!t.available ? ', booked' : original ? ', current time':''}"
          ${original?'class="original" disabled':t.available?'':'disabled'}>${time(t.start)}</button>`;
      }).join('')}</div></article>`;
  }).join('');
  const key = document.activeElement.dataset.id;
  const html = `${!canBook ? `<div class="banner">No open starts in this view.
     <button class="text" data-action="more">Try another time</button></div>`:''}
     <div class="grid">${cards}</div>`;
  if ($('#results').rendered === html) return;
  $('#results').innerHTML = html;
  $('#results').rendered = html;
  if (key && /^\d+-\d+$/.test(key)) $(`[data-id="${key}"]`)?.focus({preventScroll:true});
}

export function chooseDay(day) {
  if (!day || day < state.session.today || day > lastDay()) return;
  state.date = day;
  const dayOffset = (Date.parse(day) - Date.parse(state.session.today)) / 86400000;
  state.firstDay = addDays(state.session.today, 7 * Math.floor(dayOffset / 7));
  return schedule();
}

export function getSlot(key) {
  const [courtId, start] = key.split('-').map(Number);
  const {court,price} = results.find(row => row.court.id === courtId);
  return {courtId, start, date:state.date, duration:state.duration, amount:price, court:court.name, sport:court.sport};
}

export function matchDialog() {
  show('Find a time', `<p>Search the next seven days for the earliest session that fits your plans.</p>
    <form id="match-form">
      <label>Sport</label>${selectControl('match-sport', sports, state.sport, 'Sport', state.sport)}
      <div class="fields"><div><label>Duration</label>${selectControl('match-duration',durationOptions(),state.duration,'Duration','clock')}</div>
      <div><label>Time of day</label>${selectControl('match-period',periodOptions,state.period,'Time of day','filter')}</div></div>
      <label for="budget">Maximum price in NOK (optional)</label>
      <input type="number" min="1" max="10000" id="budget" name="budget" placeholder="Any price">
      <button class="primary full">Find open courts ${icon('arrow')}</button></form>`);
}

export async function findMatches(form) {
  const sport = form.get('match-sport'), duration = Number(form.get('match-duration'));
  const period = form.get('match-period');
  const query = new URLSearchParams({sport, duration, period});
  if (form.get('budget')) query.set('budget', form.get('budget'));
  suggestions = await api('/suggestions?' + query);
  if (!$('#match-form')) return;
  show('Suggested sessions', `<p>${sport} · ${duration} min · ${period}</p>
    ${suggestions.map((item,index) => `<button class="match" data-action="suggestion" data-id="${index}">
      <span>${formatDate(item.date,{weekday:'short',day:'numeric',month:'short'})} · ${time(item.start)}<small>${item.court}</small></span>
      <b>${item.amount} kr</b> ${icon('arrow')}</button>`).join('') || '<p>No sessions found. Try a higher budget or another time.</p>'}
    <button class="text full" data-action="match">Change search</button>`);
}

export const getSuggestion = index => suggestions[index];
export function review(item) {
  const moving = !!state.moving;
  const block = !moving && state.session.user.admin;
  show(moving ? 'Review new time' : 'Review booking', `${summary(item)}
    <div class="row total"><span>${moving?'Original price':'Total'}</span><b>${item.amount} kr</b></div>
    <p>${moving ? 'Your original time stays reserved until the move succeeds.' :
      'Pay at the club. You can move or cancel before your session starts.'}</p>
    <button class="primary full" data-action="confirm">${moving?'Confirm new time':'Confirm booking'} ${icon('arrow')}</button>
    ${block ? '<button class="text full" data-action="block">Block for maintenance instead</button>':''}`);
}
export function confirmed(b) {
  show(b.block ? 'Court blocked' : 'You’re booked!', `${summary(b)}
    <p>Reference <b>${b.reference}</b> · ${b.payment}</p>
    ${!b.block ? `<a class="primary full" href="/api/bookings/${b.id}/calendar">${icon('calendar')} Add to calendar</a>` : ''}
    <button class="text full" data-action="${b.block?'dashboard':'mine'}">${b.block?'Open schedule':'View my bookings'} ${icon('arrow')}</button>`,
    `<div class="success">${icon('check',28)}</div>`);
}
