import { $, main, state as s, popup, escapeText, api, addDays, lastDay,
  show, toast, report, summary } from './common.js';
import { icon } from './icons.js';
import { schedule, refresh, paintSlots, chooseDay, getSlot, matchDialog, findMatches,
  getSuggestion, review, confirmed } from './schedule.js';
import { login, profile, clubInfo, bookings, dashboard, lookup } from './views.js';

let selection = null;
let resume = false;
const page = () => location.hash.slice(1) || 'book';

function header() {
  const user = s.session.user;
  const links = [['book','Book a court'],['mine','My bookings'],['info','Club info']];
  if (user?.admin) links.push(['admin','Dashboard']);
  $('nav').innerHTML = links.map(([key,name]) =>
    `<a href="#${key}" ${page() === key?'aria-current="page"':''}>${name}</a>`).join('');
  $('#account').innerHTML = user ?
    `<button data-action="profile" class="profile" aria-label="Account">
       <b>${escapeText(Array.from(user.name)[0].toUpperCase())}</b><span>${escapeText(user.name.split(' ')[0])}</span>${icon('down',15)}</button>` :
    `<button class="text" data-action="signin">Sign in</button><button class="primary" data-action="join">Join club ${icon('arrow',17)}</button>`;
  document.title = 'Rally · ' + ($('nav [aria-current]')?.textContent || 'Book a court');
}

async function render() {
  popup.close();
  header();
  if (page() !== 'book') s.moving = null;
  if (page() === 'info') return clubInfo();
  if (page() === 'mine') return bookings();
  if (page() === 'admin' && s.session.user?.admin) return dashboard();
  if (page() !== 'book') return go('book');
  return schedule();
}
function go(target) {
  popup.close();
  if (location.hash === '#' + target) return render();
  location.hash = target;
}

async function signedIn() {
  s.session = await api('/session');
  popup.close();
  header();
  if (resume && selection) {
    resume = false;
    review(selection);
  } else if (s.session.user.admin) await go('admin');
  else await render();
}

function pick(item) {
  selection = item;
  if (!s.session.user) {
    resume = true;
    login();
  } else review(item);
}

async function reserve(block) {
  const {courtId, date, start, duration} = selection;
  const url = block ? '/admin/blocks' : s.moving ? '/bookings/' + s.moving.id : '/bookings';
  try {
    const booking = await api(url, s.moving ? 'PUT':'POST', {courtId, date, start, duration});
    s.moving = null;
    s.adminDay = date;
    s.sport = selection.sport;
    s.duration = duration;
    s.period = 'All times';
    s.tab = 'Upcoming';
    confirmed(booking);
    await chooseDay(date);
  } catch (error) {
    if (error.status === 409) {
      popup.close();
      await refresh();
    }
    throw error;
  }
}

async function click(action, id) {
  switch (action) {
    case 'close': return popup.close();
    case 'signin': resume = false; return login();
    case 'join': resume = false; return login(true);
    case 'login': return login();
    case 'register': return login(true);
    case 'demo': await api('/account/demo/' + id,'POST'); return signedIn();
    case 'profile': return profile();
    case 'logout':
      await api('/account/logout','POST');
      s.session = await api('/session');
      resume = false; s.moving = null; selection = null;
      return go('book');
    case 'sport': s.sport = id; return schedule();
    case 'day': return chooseDay(id);
    case 'prev': return chooseDay(addDays(s.date,-7));
    case 'next': return chooseDay(addDays(s.date,7));
    case 'more': s.period = 'All times'; return chooseDay(s.date === lastDay() ? s.session.today : addDays(s.date,1));
    case 'slot': return pick(getSlot(id));
    case 'match': return matchDialog();
    case 'suggestion': return pick(getSuggestion(id));
    case 'confirm': return reserve(false);
    case 'block': return reserve(true);
    case 'dashboard': return go('admin');
    case 'mine': s.tab = 'Upcoming'; return go('mine');
    case 'tab': s.tab = id; return bookings();
    case 'move': {
      const item = lookup(id);
      Object.assign(s, { moving:item, duration:item.duration, date:item.date, sport:item.sport, period:'All times' });
      s.firstDay = addDays(s.session.today, 7 * Math.floor((Date.parse(item.date)-Date.parse(s.session.today)) / 604800000));
      return go('book');
    }
    case 'stop-move': s.moving = null; return go('mine');
    case 'cancel': {
      const item = lookup(id);
      const label = item.block ? 'Release court' : 'Cancel booking';
      const paid = item.payment.startsWith('Paid');
      return show(label + '?', `${summary(item)}<p>${paid ? 'Club staff will handle your refund. ':''}This time will become available to other players.</p>
        <button class="destructive full" data-action="delete" data-id="${id}">${label}</button>
        <button class="text full" data-action="close">Keep reservation</button>`);
    }
    case 'delete': await api('/bookings/' + id,'DELETE'); toast('Reservation released.'); return render();
    case 'settle': {
      const item = lookup(id);
      const refund = item.payment === 'Refund due';
      return show(refund?'Record refund?':'Record payment?', `${summary(item)}
        <p>Confirm that you have already ${refund?'refunded':'received'} ${item.amount} kr. This action only updates the club record.</p>
        <button class="primary full" data-action="record" data-id="${id}">Confirm</button>`);
    }
    case 'record': await api('/admin/settle/' + id,'POST'); toast('Payment status updated.'); return render();
    case 'pay': {
      const checkout = await api('/bookings/' + id + '/checkout','POST');
      if (checkout?.url) location.assign(checkout.url);
      else await render();
      return;
    }
    case 'abandon': await api('/bookings/' + id + '/checkout/close','POST'); return render();
  }
}

async function guarded(button, job) {
  if (button) button.disabled = true;
  const error = $('#dialog .error');
  if (error) error.hidden = true;
  try { await job(); }
  catch (e) { report(e); }
  finally { if (button) button.disabled = false; }
}

document.addEventListener('click', e => {
  const button = e.target.closest('button[data-action]');
  if (button) guarded(button, () => click(button.dataset.action, button.dataset.id));
});
popup.addEventListener('submit', e => {
  e.preventDefault();
  const form = e.target;
  const data = new FormData(form);
  guarded(form.querySelector('button'), async () => {
    if (form.id === 'match-form') return findMatches(data);
    await api('/account/' + form.id, 'POST', Object.fromEntries(data));
    await signedIn();
  });
});
document.addEventListener('change', e => {
  const {id, value, validity} = e.target;
  if (!value || !validity?.valid) return;
  guarded(null, async () => {
    switch (id) {
      case 'date': return chooseDay(value);
      case 'duration': s.duration = Number(value); return schedule();
      case 'period': s.period = value; return paintSlots();
      case 'admin-date': s.adminDay = value; return dashboard();
      case 'admin-sport': s.adminSport = value; return dashboard();
    }
  });
});

window.addEventListener('hashchange', () => {
  resume = false;
  window.scrollTo(0,0);
  guarded(null, render);
});

async function start() {
  [s.session, s.courts] = await Promise.all([api('/session'),api('/courts')]);
  s.firstDay = s.adminDay = s.session.today;
  s.date = addDays(s.session.today, s.session.minute >= 15*60 ? 1 : 0);
  const params = new URLSearchParams(location.search);
  const booking = params.get('return') || params.get('back');
  if (booking && s.session.user && /^[a-f0-9-]{36}$/i.test(booking)) {
    const operation = params.has('back') ? 'close':'sync';
    history.replaceState(null, '', '/#mine');
    await api(`/bookings/${booking}/checkout/${operation}`, 'POST').catch(report);
  }
  await render();
  setInterval(async () => {
    if (document.hidden || popup.open || page() !== 'book') return;
    try {
      const session = await api('/session');
      if (session.today !== s.session.today || session.user?.email !== s.session.user?.email) location.reload();
      else await refresh();
    } catch { toast('Unable to refresh the schedule. Check your connection.'); }
  }, 30000);
}
start().catch(error => {
  main.innerHTML = '<h2>Could not load the club</h2><p>Refresh this page to try again.</p>';
  report(error);
});
