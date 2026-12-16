import { icon } from './icons.js';

export const $ = selector => document.querySelector(selector);
export const main = $('#main');
export const popup = $('#dialog');
export const state = {
  session: null, sport: 'Tennis', duration: 60, date: '', firstDay: '', period: 'All times',
  courts: [], moving: null, adminDay: '', adminSport: 'All sports', tab: 'Upcoming'
};
export function escapeText(value) {
  const el = document.createElement('span');
  el.textContent = value;
  return el.innerHTML;
}
export const time = minutes => [Math.floor(minutes / 60), minutes % 60]
  .map(n => String(n).padStart(2,'0')).join(':');
export const addDays = (date, days) => new Date(Date.parse(date) + days * 86400000).toISOString().slice(0,10);
export const formatDate = (date, options = { weekday: 'long', day:'numeric', month:'long' }) =>
  new Date(date).toLocaleDateString('en-GB', { ...options, timeZone:'UTC' });
export const lastDay = () => addDays(state.session.today, state.session.horizon - 1);

export async function api(path, method = 'GET', body) {
  const response = await fetch('/api' + path, {
    method, headers: method === 'GET' ? {} : { 'Content-Type':'application/json', 'X-CSRF': state.session.token },
    body: body == null ? undefined : JSON.stringify(body)
  });
  if (response.status === 204) return;
  const data = await response.json().catch(() => null);
  if (!response.ok) {
    const messages = {401:'Please sign in to continue.', 403:'You do not have access to this action.',
      429:'Too many attempts. Try again in a minute.', 404:'This item could not be found.'};
    const error = new Error((response.status < 500 && data?.detail) || messages[response.status]
      || 'Could not complete that request. Please try again.');
    error.status = response.status;
    throw error;
  }
  return data;
}

export function show(title, content, lead = '') {
  popup.innerHTML = `<div class="modal"><button data-action="close" class="icon close" aria-label="Close">${icon('close')}</button>
    ${lead}<h2 id="dialog-title">${title}</h2>${content}<p class="error" role="alert" hidden></p></div>`;
  if (!popup.open) popup.showModal();
  const field = popup.querySelector('input:not([type=hidden]),select');
  if (field) field.focus();
  else popup.querySelector('button').focus();
}
let toastTimer;
export function toast(message) {
  const el = $('#toast');
  el.textContent = message;
  el.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => el.hidden = true, 4200);
}
export function report(error) {
  if (popup.open && $('#dialog .error')) {
    $('#dialog .error').textContent = error.message;
    $('#dialog .error').hidden = false;
  } else toast(error.message);
}

export function selectControl(id, options, selected, label, symbol) {
  const names = options.map(value => Array.isArray(value) ? value : [value,value]);
  return `<label class="control">${icon(symbol)}
    <select id="${id}" name="${id}" aria-label="${label}">
    ${names.map(([value,text]) => `<option value="${value}" ${value == selected ? 'selected':''}>${text}</option>`).join('')}
    </select>${icon('down',15)}</label>`;
}

export const durationOptions = () => state.session.durations.map(n => [n, n + ' min']);
export const periodOptions = ['All times','Morning','Afternoon','Evening'];
export const sports = ['Tennis','Padel','Squash'];
export const periodOf = minute => minute < 720 ? 'Morning' : minute < 1020 ? 'Afternoon' : 'Evening';
export const dateInput = (id, date, limited = true) => `<label class="control date">${icon('calendar')}
  ${formatDate(date, limited ? { month:'long', year:'numeric' } : { day:'numeric', month:'short', year:'numeric' })}
  ${icon('down',15)}
  <input type="date" aria-label="Choose date" id="${id}" value="${date}"
    ${limited ? `min="${state.session.today}" max="${lastDay()}"` : 'min="2000-01-01" max="2100-12-31"'}>
  </label>`;
export const range = item => `${time(item.start)} – ${time(item.start + item.duration)}`;
export const summary = item => `<div class="summary">
  <strong>${icon(item.sport)} ${item.sport} · ${item.court}</strong>
  <div>${icon('calendar')} ${formatDate(item.date)}</div>
  <div>${icon('clock')} ${range(item)} · ${item.duration} min</div></div>`;
