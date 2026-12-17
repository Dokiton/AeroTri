/* Интерфейс: экраны, карточки тренировок, формы. */
(function () {
  'use strict';
  const App = (window.App = window.App || {});
  const E = App.engine;
  const D = App.dates;
  const F = App.faq;

  /* ---------- DOM-хелперы ---------- */
  const h = (tag, attrs, ...kids) => {
    const el = document.createElement(tag);
    Object.entries(attrs || {}).forEach(([k, v]) => {
      if (v == null || v === false) return;
      if (k === 'class') el.className = v;
      else if (k === 'html') el.innerHTML = v;
      else if (k.startsWith('on')) el.addEventListener(k.slice(2), v);
      else if (['value', 'checked', 'disabled', 'selected'].includes(k)) el[k] = v;
      else el.setAttribute(k, v === true ? '' : v);
    });
    const add = (k) => {
      if (k == null || k === false) return;
      if (Array.isArray(k)) k.forEach(add);
      else el.appendChild(k.nodeType ? k : document.createTextNode(String(k)));
    };
    kids.forEach(add);
    return el;
  };

  const ROUTES = [
    ['plan', 'План', '📅'],
    ['generator', 'Тренировка', '⚡'],
    ['progress', 'Прогресс', '📈'],
    ['coach', 'Вопросы', '💬'],
    ['profile', 'Профиль', '👤'],
  ];
  const ui = { plan: { ws: null, sel: null, fbFor: null }, gen: { sport: null, type: 'vo2', minutes: '', result: null }, faq: { cat: 'Все', q: '' } };

  let toastTimer;
  function toast(msg) {
    let t = document.getElementById('toast');
    if (!t) { t = h('div', { id: 'toast', role: 'status' }); document.body.appendChild(t); }
    t.textContent = msg;
    t.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => t.classList.remove('show'), 4500);
  }

  /* ---------- общие компоненты ---------- */
  const zname = (z) => 'Z' + z + ' · ' + E.ZONES[z].name;
  const zchip = (z) => h('span', { class: 'zchip z' + z, title: E.ZONES[z].rpe }, 'Z' + z, h('span', { class: 'zn' }, ' ' + E.ZONES[z].name));
  const tg = (label, value, title) => h('span', { class: 'tg', title }, h('i', null, label), h('b', null, value));

  function targetChips(p, sport, z) {
    const t = E.targets(p, sport, z);
    const out = [tg('ЧСС', t.hr[0] + '–' + t.hr[1], 'уд/мин' + (sport === 'swim' ? ' (в воде ниже на ~8)' : ''))];
    if (t.power) out.push(tg('Мощность', t.power[0] + '–' + t.power[1] + ' Вт'));
    if (t.pace) out.push(tg('Темп', E.fmtClock(t.pace.lo) + '–' + E.fmtClock(t.pace.hi) + ' ' + t.pace.unit));
    if (!t.power && !t.pace) out.push(tg('RPE', t.rpe.split(' ')[0] + '/10', t.rpe));
    return out;
  }

  function segments(blocks) {
    const segs = [];
    blocks.forEach((b) => {
      if (b.kind === 'steady') { segs.push({ sec: b.sec, z: b.zone, label: b.name }); return; }
      for (let s = 0; s < b.sets; s++) {
        for (let r = 0; r < b.reps; r++) {
          segs.push({ sec: b.workSec, z: b.workZone, label: b.name + ' · работа' });
          if (r < b.reps - 1) segs.push({ sec: b.restSec, z: b.restZone, label: 'Отдых' });
        }
        if (s < b.sets - 1) segs.push({ sec: b.setRestSec, z: 1, label: 'Отдых между сериями' });
      }
    });
    return segs;
  }

  function profileBar(w) {
    const segs = segments(w.blocks);
    const total = segs.reduce((s, x) => s + x.sec, 0);
    return h('div', { class: 'pbar', role: 'img', 'aria-label': 'Профиль интенсивности тренировки' },
      segs.map((x) => h('span', { class: 'pseg z' + x.z, style: 'flex:' + x.sec / total + ' 1 0;height:' + (18 + x.z * 16) + '%', title: x.label + ' · ' + E.fmtClock(x.sec) + ' · Z' + x.z })));
  }

  function zoneStrip(w) {
    const tot = w.zoneSec.reduce((a, b) => a + b, 0) || 1;
    return h('div', { class: 'zstrip' },
      h('div', { class: 'zbar' }, w.zoneSec.map((s, i) => (s ? h('span', { class: 'z' + (i + 1), style: 'flex:' + s / tot + ' 1 0', title: 'Z' + (i + 1) + ': ' + Math.round(s / 60) + ' мин' }) : null))),
      h('div', { class: 'zleg' }, w.zoneSec.map((s, i) => (s >= 60 ? h('span', null, h('i', { class: 'z' + (i + 1) }), 'Z' + (i + 1) + ' ' + Math.round(s / 60) + ' мин') : null))));
  }

  function stepRow(p, b) {
    const sport = b.sport;
    if (b.kind === 'steady') {
      const dist = E.distance(p, sport, b.zone, b.sec);
      return h('div', { class: 'step' },
        h('div', { class: 'st-time' }, b.sec < 600 ? E.fmtClock(b.sec) : E.fmtDur(b.sec)),
        h('div', { class: 'st-main' },
          h('div', { class: 'st-name' }, b.name, dist ? h('span', { class: 'dist' }, dist) : null),
          b.note ? h('div', { class: 'st-note' }, b.note) : null,
          h('div', { class: 'st-tg' }, zchip(b.zone), targetChips(p, sport, b.zone))));
    }
    const distW = E.distance(p, sport, b.workZone, b.workSec);
    const head = b.sets > 1 ? b.sets + ' × ' + b.reps + ' × ' + E.fmtClock(b.workSec) : b.reps + ' × ' + E.fmtClock(b.workSec);
    return h('div', { class: 'step interval' },
      h('div', { class: 'st-time big' }, head),
      h('div', { class: 'st-main' },
        h('div', { class: 'st-name' }, b.name),
        b.note ? h('div', { class: 'st-note' }, b.note) : null,
        h('div', { class: 'sub work' }, h('span', { class: 'sub-l' }, 'Работа ' + E.fmtClock(b.workSec) + (distW ? ' ' + distW : '')), zchip(b.workZone), targetChips(p, sport, b.workZone)),
        h('div', { class: 'sub rest' }, h('span', { class: 'sub-l' }, 'Отдых ' + E.fmtClock(b.restSec)), zchip(b.restZone), targetChips(p, sport, b.restZone)),
        b.sets > 1 ? h('div', { class: 'sub rest' }, h('span', { class: 'sub-l' }, 'Между сериями ' + E.fmtClock(b.setRestSec)), zchip(1)) : null));
  }

  function workoutCard(w, p, actions) {
    const info = E.SPORTS[w.sport];
    const main = w.zoneSec.map((s, i) => [s, i + 1]).sort((a, b) => b[0] - a[0])[0];
    const hard = w.zoneSec[3] + w.zoneSec[4];
    return h('article', { class: 'wcard' },
      h('header', { class: 'wc-head' },
        h('div', { class: 'wc-sport ' + w.sport }, info.icon + ' ' + info.name),
        h('h3', null, w.title),
        h('div', { class: 'wc-tags' },
          w.deload ? h('span', { class: 'tag warn' }, 'Разгрузочная неделя') : null,
          w.level ? h('span', { class: 'tag' }, 'Уровень ' + (w.level.index + 1) + ' из ' + (w.level.max + 1)) : null)),
      h('div', { class: 'metrics' },
        h('div', null, h('span', null, 'Длительность'), h('b', null, E.fmtDur(w.totalSec))),
        h('div', null, h('span', null, 'Основная зона'), h('b', null, 'Z' + main[1] + ' · ' + Math.round(main[0] / 60) + ' мин')),
        h('div', null, h('span', null, 'Тяжёлая работа Z4–5'), h('b', null, hard ? Math.round(hard / 60) + ' мин' : '—'))),
      profileBar(w),
      zoneStrip(w),
      h('div', { class: 'steps' }, w.blocks.map((b) => stepRow(p, b))),
      h('div', { class: 'effect' }, h('h4', null, 'Тренировочный эффект'), h('p', null, w.effect)),
      h('div', { class: 'tips' }, h('h4', null, 'Как выполнять'), h('ul', null, w.tips.map((t) => h('li', null, t)))),
      actions || null);
  }

  /* ---------- шапка и каркас ---------- */
  function header(route) {
    const dark = document.documentElement.dataset.theme !== 'light';
    return h('header', { class: 'top' },
      h('a', { class: 'brand', href: '#plan' }, h('span', { class: 'logo' }, '◖◗'), h('span', null, 'Aero', h('b', null, 'Tri'))),
      h('nav', { class: 'nav' }, ROUTES.map(([id, name, icon]) => h('a', { href: '#' + id, class: id === route ? 'active' : '', 'aria-current': id === route ? 'page' : null }, h('span', { class: 'ico' }, icon), h('span', { class: 'lbl' }, name)))),
      h('button', { class: 'theme', title: 'Сменить тему', 'aria-label': 'Сменить тему', onclick: () => {
        const next = document.documentElement.dataset.theme === 'light' ? 'dark' : 'light';
        document.documentElement.dataset.theme = next;
        try { localStorage.setItem('aerotri.theme', next); } catch (e) { /* ignore */ }
        render();
      } }, dark ? '☀️' : '🌙'));
  }

  /* ---------- ПРОФИЛЬ ---------- */
  function viewProfile() {
    const s = App.state;
    const p = s.profile || {};
    const first = !s.profile;
    const f = (label, input, hint) => h('label', { class: 'field' }, h('span', { class: 'fl' }, label), input, hint ? h('small', null, hint) : null);
    const num = (name, val, attrs) => h('input', Object.assign({ type: 'number', name, value: val != null ? val : '', inputmode: 'decimal' }, attrs));
    const txt = (name, val, ph) => h('input', { type: 'text', name, value: val != null ? val : '', placeholder: ph, inputmode: 'numeric', autocomplete: 'off' });
    const sel = (name, opts, cur) => h('select', { name }, Object.entries(opts).map(([k, v]) => h('option', { value: k, selected: k === cur }, v)));

    const errors = h('ul', { class: 'errors', role: 'alert' });
    const sportBox = h('div', { class: 'chips-in' }, ['swim', 'bike', 'run'].map((k) =>
      h('label', { class: 'chk' }, h('input', { type: 'checkbox', name: 'sport_' + k, checked: (p.sports || (first ? ['run'] : [])).includes(k) }), h('span', null, E.SPORTS[k].icon + ' ' + E.SPORTS[k].name))));

    const form = h('form', { class: 'card form', novalidate: true },
      h('h2', null, 'Профиль и калибровка'),
      h('fieldset', null, h('legend', null, '1. Ваши цели'),
        h('div', { class: 'field' }, h('span', { class: 'fl' }, 'Виды спорта'), sportBox),
        h('div', { class: 'row3' },
          f('Уровень подготовки', sel('level', E.LEVELS, p.level || 'intermediate')),
          f('Время в неделю, часов', num('hours', p.hours != null ? p.hours : 6, { min: 1, max: 25, step: 0.5 })),
          f('Цель', sel('goal', E.GOALS, p.goal || 'base')))),
      h('fieldset', null, h('legend', null, '2. Базовые метрики'),
        h('div', { class: 'row3' },
          f('Пульс покоя, уд/мин', num('hrRest', p.hrRest, { min: 30, max: 100, placeholder: '55' }), 'Утром, лёжа, до подъёма'),
          f('Максимальный пульс', num('hrMax', p.hrMax, { min: 120, max: 230, placeholder: '188' }), 'Если не знаете — укажите возраст'),
          f('Возраст', num('age', p.age, { min: 10, max: 90, placeholder: '35' }))),
        h('div', { class: 'row3' },
          f('FTP, Вт (вело)', num('ftp', p.ftp, { min: 50, max: 600, placeholder: '220' })),
          f('Пороговый темп бега, мин/км', txt('runPace', p.runPace ? E.fmtClock(p.runPace) : '', '5:00')),
          f('CSS плавания, мин/100 м', txt('swimCss', p.swimCss ? E.fmtClock(p.swimCss) : '', '1:45'))),
        h('div', { class: 'row3' }, f('VO2max (если известен)', num('vo2max', p.vo2max, { min: 20, max: 90, placeholder: '50' }), 'мл/кг/мин, по часам или тесту')),
        h('p', { class: 'muted' }, 'Без FTP или темпа зоны будут показаны по пульсу и ощущениям (RPE).')),
      h('details', { class: 'calc' }, h('summary', null, 'Калькуляторы тестов'),
        h('div', { class: 'calc-grid' },
          calc('FTP по 20-минутному тесту', 'Средняя мощность, Вт', (v, form) => { form.elements.ftp.value = Math.round(v * 0.95); }, (x) => +x),
          calc('Пороговый темп бега', 'Средний темп, м:сс на км (30-мин ровный максимум)', (v, form) => { form.elements.runPace.value = E.fmtClock(v); }, E.parseClock),
          calc('CSS по заплывам 200 и 400 м', 'Время 200 м, м:сс', null, null, true),
          calc('Максимальный пульс по возрасту', 'Возраст', (v, form) => { form.elements.hrMax.value = Math.round(208 - 0.7 * v); form.elements.age.value = v; }, (x) => +x),
          calc('Оценка VO2max (формула Уса)', 'Нужны пульс покоя и максимальный', null, null, false, true))),
      errors,
      h('div', { class: 'actions' },
        h('button', { class: 'btn primary', type: 'submit' }, first ? 'Создать план' : 'Сохранить и пересчитать'),
        first ? h('button', { class: 'btn', type: 'button', onclick: () => loadDemo('progress') }, 'Демо-профиль с историей') : null));

    // калькуляторы, которые меняют форму (используют общую форму через замыкание)
    function calc(title, label, apply, parse, css, vo2) {
      const input = h('input', { type: 'text', placeholder: '—', inputmode: 'decimal', autocomplete: 'off' });
      const input2 = css ? h('input', { type: 'text', placeholder: '—', inputmode: 'decimal', autocomplete: 'off' }) : null;
      const out = h('span', { class: 'calc-out' });
      const go = h('button', { class: 'btn sm', type: 'button', onclick: () => {
        out.textContent = '';
        if (css) {
          const a = E.parseClock(input.value), b = E.parseClock(input2.value);
          if (!a || !b || b <= a) { out.textContent = 'Введите время в формате м:сс (400 м больше 200 м)'; return; }
          const v = Math.round((b - a) / 2);
          form.elements.swimCss.value = E.fmtClock(v);
          out.textContent = 'CSS = ' + E.fmtClock(v) + ' на 100 м ✓';
          return;
        }
        if (vo2) {
          const max = E.hrMax({ hrMax: +form.elements.hrMax.value || null, age: +form.elements.age.value || null });
          const rest = +form.elements.hrRest.value;
          if (!rest) { out.textContent = 'Укажите пульс покоя'; return; }
          const v = E.estimateVo2(max, rest);
          form.elements.vo2max.value = v;
          out.textContent = '≈ ' + v + ' мл/кг/мин ✓ (оценка, ±10%)';
          return;
        }
        const v = parse(input.value);
        if (!v || v <= 0) { out.textContent = 'Введите значение'; return; }
        apply(v, form);
        out.textContent = 'Заполнено ✓';
      } }, 'Рассчитать');
      return h('div', { class: 'calc-item' }, h('b', null, title),
        vo2 ? null : h('label', null, label, input),
        css ? h('label', null, 'Время 400 м, м:сс', input2) : null,
        h('div', { class: 'calc-act' }, go, out));
    }

    form.addEventListener('submit', (ev) => {
      ev.preventDefault();
      const el = form.elements;
      const errs = [];
      const sports = ['swim', 'bike', 'run'].filter((k) => el['sport_' + k].checked);
      const n = (name) => (el[name].value.trim() === '' ? null : +el[name].value);
      const hours = n('hours'), hrRest = n('hrRest'), hrMax = n('hrMax'), age = n('age'), ftp = n('ftp'), vo2max = n('vo2max');
      const runPace = el.runPace.value.trim() ? E.parseClock(el.runPace.value) : null;
      const swimCss = el.swimCss.value.trim() ? E.parseClock(el.swimCss.value) : null;
      if (!sports.length) errs.push('Выберите хотя бы один вид спорта.');
      if (!hours || hours < 1 || hours > 25) errs.push('Время в неделю: от 1 до 25 часов.');
      if (!hrMax && !age) errs.push('Укажите максимальный пульс или возраст — по ним считаются зоны.');
      if (hrMax && (hrMax < 120 || hrMax > 230)) errs.push('Максимальный пульс должен быть в пределах 120–230.');
      if (hrRest && (hrRest < 30 || hrRest > 100)) errs.push('Пульс покоя: 30–100 уд/мин.');
      if (hrMax && hrRest && hrMax - hrRest < 40) errs.push('Максимальный пульс должен быть заметно выше пульса покоя.');
      if (ftp && (ftp < 50 || ftp > 600)) errs.push('FTP: 50–600 Вт.');
      if (el.runPace.value.trim() && (!runPace || runPace < 120 || runPace > 600)) errs.push('Темп бега: формат м:сс, от 2:00 до 10:00 на км.');
      if (el.swimCss.value.trim() && (!swimCss || swimCss < 60 || swimCss > 240)) errs.push('CSS: формат м:сс, от 1:00 до 4:00 на 100 м.');
      errors.replaceChildren(...errs.map((e) => h('li', null, e)));
      if (errs.length) { errors.scrollIntoView({ block: 'center', behavior: 'smooth' }); return; }
      const prev = App.state.profile;
      App.state.profile = {
        sports, level: el.level.value, hours, goal: el.goal.value, age, hrRest, hrMax, ftp, runPace, swimCss, vo2max,
        rev: (prev ? prev.rev : 0) + 1,
        startWeek: prev ? prev.startWeek : D.weekStart(D.today()),
      };
      if (!prev) { App.state.adapt = {}; App.state.plans = {}; }
      App.save();
      toast(prev ? 'Профиль сохранён, план пересчитан.' : 'Профиль создан — вот ваша первая неделя.');
      if (!prev) location.hash = '#plan';
      render();
    });

    const wrap = h('section', { class: 'view' });
    if (first) wrap.appendChild(h('div', { class: 'hero' }, h('h1', null, 'Выносливость без угадывания'), h('p', null, 'Укажите виды спорта и базовые метрики — приложение построит зоны, недельный план и интервальные тренировки (4×4, 5×3, Z2), а нагрузка будет подстраиваться по вашим отметкам «легко / нормально / тяжело». Данные хранятся только в вашем браузере.')));
    wrap.appendChild(form);
    if (!first) {
      wrap.appendChild(zonesCard(p));
      wrap.appendChild(dataCard());
    }
    return wrap;
  }

  function zonesCard(p) {
    const sports = ['swim', 'bike', 'run'].filter((k) => p.sports.includes(k));
    return h('div', { class: 'card' }, h('h2', null, 'Ваши зоны'),
      h('p', { class: 'muted' }, 'Пульс — по резерву ЧСС (Карвонен): покой ' + E.hrRest(p) + ', максимум ' + E.hrMax(p) + '. Мощность — % от FTP, темп — % от порогового темпа.'),
      h('div', { class: 'zgrid' }, sports.map((sp) => {
        const sample = E.targets(p, sp, 1);
        const unit = sample.power || sp === 'bike' ? 'Мощность' : 'Темп';
        return h('div', null, h('h4', null, E.SPORTS[sp].icon + ' ' + E.SPORTS[sp].name),
          h('table', { class: 'ztable' }, h('thead', null, h('tr', null, h('th', null, 'Зона'), h('th', null, 'ЧСС'), h('th', null, unit), h('th', null, 'RPE'))),
            h('tbody', null, [1, 2, 3, 4, 5].map((z) => {
              const t = E.targets(p, sp, z);
              const extra = t.power ? t.power[0] + '–' + t.power[1] + ' Вт' : t.pace ? E.fmtClock(t.pace.lo) + '–' + E.fmtClock(t.pace.hi) + ' ' + t.pace.unit : '—';
              return h('tr', null, h('td', null, zchip(z)), h('td', { class: 'num' }, t.hr[0] + '–' + t.hr[1]), h('td', { class: 'num' }, extra), h('td', { class: 'num' }, t.rpe.split(' ')[0]));
            }))));
      })));
  }

  function dataCard() {
    const file = h('input', { type: 'file', accept: 'application/json', hidden: true, onchange: (ev) => {
      const fl = ev.target.files[0];
      if (!fl) return;
      const rd = new FileReader();
      rd.onload = () => {
        try {
          const obj = JSON.parse(rd.result);
          if (!obj || typeof obj !== 'object' || !('profile' in obj)) throw new Error('bad');
          App.replaceState(obj);
          toast('Данные импортированы.');
          render();
        } catch (e) { toast('Не удалось прочитать файл: это не экспорт AeroTri.'); }
      };
      rd.readAsText(fl);
    } });
    return h('div', { class: 'card' }, h('h2', null, 'Данные'),
      h('p', { class: 'muted' }, 'Все данные хранятся в браузере на этом устройстве. Сделайте экспорт, чтобы перенести их или сохранить копию.'),
      h('div', { class: 'actions' },
        h('button', { class: 'btn', onclick: () => {
          const a = h('a', { href: URL.createObjectURL(new Blob([JSON.stringify(App.state, null, 1)], { type: 'application/json' })), download: 'aerotri-' + D.today() + '.json' });
          document.body.appendChild(a); a.click(); a.remove();
        } }, 'Экспорт JSON'),
        h('button', { class: 'btn', onclick: () => file.click() }, 'Импорт JSON'),
        h('button', { class: 'btn danger', onclick: () => {
          if (confirm('Удалить профиль, план и журнал? Это нельзя отменить.')) { App.resetState(); ui.plan.ws = null; location.hash = '#profile'; render(); }
        } }, 'Стереть все данные'), file));
  }

  /* ---------- ПЛАН ---------- */
  function sessionState(ws, sess, scale) {
    return { sess, w: E.workoutFor(App.state, ws, sess, scale) };
  }

  function completeSession(ws, sess, fb) {
    const s = App.state;
    const plan = s.plans[ws];
    const scale = E.weekScale(s, ws, plan);
    const w = E.workoutFor(s, ws, sess, scale);
    const sports = w.sport === 'brick' ? ['bike', 'run'] : [w.sport];
    sess.adaptPrev = Object.fromEntries(sports.map((k) => [k, JSON.parse(JSON.stringify(E.ensureAdapt(s, k)))]));
    const date = D.addDays(ws, sess.day);
    const entry = E.makeLogEntry(w, date > D.today() ? D.today() : date, fb);
    s.log.push(entry);
    sess.status = 'done'; sess.snapshot = w; sess.logId = entry.id; sess.feedback = fb;
    const msg = E.applyFeedback(s, w, fb);
    App.save();
    ui.plan.fbFor = null;
    toast('Записано: «' + E.FEEDBACK[fb].toLowerCase() + '». Следующая нагрузка → ' + msg);
    render();
  }

  function undoSession(ws, sess) {
    const s = App.state;
    if (sess.logId) s.log = s.log.filter((l) => l.id !== sess.logId);
    if (sess.adaptPrev) Object.entries(sess.adaptPrev).forEach(([k, v]) => (s.adapt[k] = v));
    ['snapshot', 'logId', 'feedback', 'adaptPrev'].forEach((k) => delete sess[k]);
    sess.status = 'planned';
    App.save();
    render();
  }

  function sessionActions(ws, sess, w) {
    const wrap = h('div', { class: 'wc-actions' });
    if (sess.status === 'done') {
      wrap.append(h('span', { class: 'fbtag ' + sess.feedback }, '✓ Выполнено · ' + E.FEEDBACK[sess.feedback]), h('button', { class: 'btn sm', onclick: () => undoSession(ws, sess) }, 'Отменить'));
    } else if (sess.status === 'skipped') {
      wrap.append(h('span', { class: 'fbtag' }, 'Пропущено'), h('button', { class: 'btn sm', onclick: () => undoSession(ws, sess) }, 'Вернуть в план'));
    } else if (ui.plan.fbFor === sess.id) {
      wrap.append(h('div', { class: 'fb' }, h('b', null, 'Как прошла тренировка?'),
        h('div', { class: 'fb-btns' }, ['easy', 'normal', 'hard'].map((k) => h('button', { class: 'btn fb-' + k, onclick: () => completeSession(ws, sess, k) }, E.FEEDBACK[k]))),
        h('small', null, 'Оценка определит нагрузку следующих тренировок.'),
        h('button', { class: 'btn sm ghost', onclick: () => { ui.plan.fbFor = null; render(); } }, 'Отмена')));
    } else {
      const daySel = h('select', { 'aria-label': 'День недели', onchange: (ev) => { sess.day = +ev.target.value; App.save(); render(); } },
        D.WD_FULL.map((n, i) => h('option', { value: i, selected: i === sess.day }, n)));
      wrap.append(h('button', { class: 'btn primary', onclick: () => { ui.plan.fbFor = sess.id; render(); } }, 'Выполнено'),
        h('button', { class: 'btn', onclick: () => { sess.status = 'skipped'; App.save(); render(); } }, 'Пропустить'),
        h('label', { class: 'inl' }, 'День:', daySel));
    }
    return wrap;
  }

  function viewPlan() {
    const s = App.state;
    const p = s.profile;
    const today = D.today();
    const curWs = D.weekStart(today);
    if (!ui.plan.ws) ui.plan.ws = curWs;
    const ws = ui.plan.ws;
    const plan = E.ensureWeek(s, ws);
    App.save();
    const scale = plan.sessions.length ? E.weekScale(s, ws, plan) : 1;
    const items = plan.sessions.map((x) => sessionState(ws, x, scale));
    const wi = E.weekIndex(p, ws);
    const deload = E.isDeload(wi);

    if (!items.some((x) => x.sess.id === ui.plan.sel)) {
      const t = ws === curWs ? D.dayIndex(today) : -1;
      const pick = items.find((x) => x.sess.day === t) || items.find((x) => x.sess.status === 'planned' && x.sess.day >= t) || items[0];
      ui.plan.sel = pick ? pick.sess.id : null;
    }

    const plannedSec = items.filter((x) => x.sess.status !== 'skipped').reduce((a, x) => a + x.w.totalSec, 0);
    const wsEnd = D.addDays(ws, 6);
    const inWeek = s.log.filter((l) => l.date >= ws && l.date <= wsEnd);
    const doneSec = inWeek.reduce((a, l) => a + l.minutes * 60, 0);
    const pct = plannedSec ? Math.min(100, Math.round((doneSec / plannedSec) * 100)) : 0;

    const fat = E.fatigue(s);
    const days = D.WD.map((name, i) => {
      const date = D.addDays(ws, i);
      const here = items.filter((x) => x.sess.day === i);
      const manual = s.log.filter((l) => l.date === date && l.source === 'manual');
      return h('div', { class: 'day' + (date === today ? ' today' : '') + (date < today ? ' past' : '') + (!here.length && !manual.length ? ' rest' : '') },
        h('div', { class: 'day-h' }, h('b', null, name), h('span', null, D.short(date))),
        h('div', { class: 'day-b' },
          here.map(({ sess, w }) => h('button', { class: 'sess t-' + w.type + (sess.id === ui.plan.sel ? ' sel' : '') + ' st-' + sess.status, onclick: () => { ui.plan.sel = sess.id; ui.plan.fbFor = null; render(); } },
            h('span', { class: 'si' }, E.SPORTS[w.sport].icon),
            h('span', { class: 'sx' }, h('b', null, w.title), h('small', null, E.fmtDur(w.totalSec) + (sess.status === 'done' ? ' · ✓' : sess.status === 'skipped' ? ' · пропуск' : date < today ? ' · не выполнено' : ''))))),
          manual.map((l) => h('div', { class: 'sess manual' }, h('span', { class: 'si' }, E.SPORTS[l.sport].icon), h('span', { class: 'sx' }, h('b', null, 'Ручная запись'), h('small', null, l.minutes + ' мин · ✓')))),
          !here.length && !manual.length ? h('div', { class: 'restday' }, 'Отдых') : null));
    });

    const sel = items.find((x) => x.sess.id === ui.plan.sel);
    const detail = sel ? workoutCard(sel.w, p, sessionActions(ws, sel.sess, sel.w)) : h('div', { class: 'card empty' }, ws < curWs ? 'Для этой недели плана нет.' : 'На этой неделе тренировок нет.');

    return h('section', { class: 'view' },
      h('div', { class: 'week-head' },
        h('div', null, h('h1', null, D.short(ws) + ' – ' + D.short(wsEnd)),
          h('p', { class: 'muted' }, wi >= 0 ? 'Неделя ' + (wi % 4 + 1) + ' из 4 цикла' : 'До начала плана', deload ? h('span', { class: 'tag warn' }, 'разгрузка') : null)),
        h('div', { class: 'week-nav' },
          h('button', { class: 'btn', 'aria-label': 'Прошлая неделя', onclick: () => { ui.plan.ws = D.addDays(ws, -7); ui.plan.sel = null; render(); } }, '←'),
          h('button', { class: 'btn', disabled: ws === curWs, onclick: () => { ui.plan.ws = curWs; ui.plan.sel = null; render(); } }, 'Сегодня'),
          h('button', { class: 'btn', 'aria-label': 'Следующая неделя', onclick: () => { ui.plan.ws = D.addDays(ws, 7); ui.plan.sel = null; render(); } }, '→'))),
      h('div', { class: 'wk-progress' },
        h('div', { class: 'wk-nums' }, h('span', null, 'Выполнено ', h('b', null, E.fmtHours(doneSec))), h('span', null, 'План ', h('b', null, E.fmtHours(plannedSec))), h('span', null, 'Цель ', h('b', null, p.hours + ' ч'))),
        h('div', { class: 'bar', role: 'progressbar', 'aria-valuenow': pct, 'aria-valuemin': 0, 'aria-valuemax': 100 }, h('span', { style: 'width:' + pct + '%' }))),
      fat.warn ? h('div', { class: 'banner warn' }, '⚠️ За последние 7 дней вы отметили ' + fat.hard + ' тяжёлых тренировки' + (fat.spike ? ' и объём вырос более чем на 30%' : '') + '. Интервалы в плане уже облегчены — добавьте лёгкий день и сон.') : null,
      h('div', { class: 'calendar' }, days),
      detail);
  }

  /* ---------- ГЕНЕРАТОР ---------- */
  function viewGenerator() {
    const s = App.state;
    const p = s.profile;
    const avail = p.sports.slice();
    if (avail.includes('bike') && avail.includes('run')) avail.push('brick');
    if (!ui.gen.sport || !avail.includes(ui.gen.sport)) ui.gen.sport = avail[0];
    const types = ui.gen.sport === 'brick' ? { brick: E.TYPES.brick } : { endurance: E.TYPES.endurance, recovery: E.TYPES.recovery, tempo: E.TYPES.tempo, threshold: E.TYPES.threshold, vo2: E.TYPES.vo2 };
    if (!types[ui.gen.type]) ui.gen.type = Object.keys(types)[0];

    const sportSel = h('select', { id: 'g-sport', onchange: (ev) => { ui.gen.sport = ev.target.value; render(); } }, avail.map((k) => h('option', { value: k, selected: k === ui.gen.sport }, E.SPORTS[k].icon + ' ' + E.SPORTS[k].name)));
    const typeSel = h('select', { id: 'g-type', onchange: (ev) => { ui.gen.type = ev.target.value; } }, Object.entries(types).map(([k, v]) => h('option', { value: k, selected: k === ui.gen.type }, v)));
    const minIn = h('input', { type: 'number', id: 'g-min', min: 20, max: 360, step: 5, placeholder: 'авто', value: ui.gen.minutes, oninput: (ev) => { ui.gen.minutes = ev.target.value; } });
    const presets = [30, 45, 60, 90, 120].map((m) => h('button', { type: 'button', class: 'chip', onclick: () => { ui.gen.minutes = m; minIn.value = m; } }, m + ' мин'));

    const go = () => {
      const mins = ui.gen.minutes ? Math.max(20, Math.min(360, +ui.gen.minutes)) : null;
      const spec = { sport: ui.gen.sport, type: ui.gen.sport === 'brick' ? 'brick' : ui.gen.type };
      ui.gen.result = { spec: Object.assign({}, spec, { minutes: mins }), w: E.buildWorkout(s, spec, { minutes: mins }) };
      render();
    };

    const form = h('div', { class: 'card gen-form' },
      h('h2', null, 'Генератор тренировок'),
      h('p', { class: 'muted' }, 'Сложность подбирается из вашего профиля и истории отметок «легко / нормально / тяжело».'),
      h('div', { class: 'row3' },
        h('label', { class: 'field' }, h('span', { class: 'fl' }, 'Вид спорта'), sportSel),
        h('label', { class: 'field' }, h('span', { class: 'fl' }, 'Тип тренировки'), typeSel),
        h('label', { class: 'field' }, h('span', { class: 'fl' }, 'Время, мин (необязательно)'), minIn)),
      h('div', { class: 'chips' }, presets),
      h('div', { class: 'actions' }, h('button', { class: 'btn primary', onclick: go }, 'Сгенерировать')));

    const out = h('div', { class: 'gen-out' });
    if (ui.gen.result) {
      const { spec, w } = ui.gen.result;
      const daySel = h('select', { id: 'g-day' }, D.WD_FULL.map((n, i) => h('option', { value: i, selected: i === D.dayIndex(D.today()) }, n)));
      out.appendChild(workoutCard(w, p, h('div', { class: 'wc-actions' },
        h('label', { class: 'inl' }, 'Добавить в текущую неделю:', daySel),
        h('button', { class: 'btn primary', onclick: () => {
          const cur = D.weekStart(D.today());
          const plan = E.ensureWeek(App.state, cur);
          plan.sessions.push({ id: App.uid(), day: +daySel.value, sport: spec.sport, type: spec.type, role: 'custom', minutes: spec.minutes || Math.round(w.totalSec / 60), status: 'planned' });
          plan.sessions.sort((a, b) => a.day - b.day);
          App.save();
          ui.plan.ws = cur;
          toast('Тренировка добавлена в план.');
          location.hash = '#plan';
          render();
        } }, 'Добавить в план'),
        h('button', { class: 'btn', onclick: go }, 'Пересоздать'))));
    }
    return h('section', { class: 'view' }, form, out);
  }

  /* ---------- ПРОГРЕСС ---------- */
  function removeLog(id) {
    const s = App.state;
    Object.values(s.plans).forEach((pl) => pl.sessions.forEach((x) => {
      if (x.logId === id) { x.status = 'planned'; ['snapshot', 'logId', 'feedback', 'adaptPrev'].forEach((k) => delete x[k]); }
    }));
    s.log = s.log.filter((l) => l.id !== id);
    App.save();
    render();
  }

  function viewProgress() {
    const s = App.state;
    const weeks = E.weeklyStats(s, 8);
    const hrs = (m) => m / 60;
    const volume = App.charts.stacked(weeks.map((w) => w.label),
      [['swim', 'Плавание', 'var(--c-swim)'], ['bike', 'Велоспорт', 'var(--c-bike)'], ['run', 'Бег', 'var(--c-run)']].map(([k, name, color]) => ({ name, color, values: weeks.map((w) => hrs(w.sport[k])) })),
      { title: 'Объём по видам спорта, часов в неделю' });
    const zoneNames = ['Z1 Восстановление', 'Z2 Аэробная', 'Z3 Темп', 'Z4 Порог', 'Z5 VO2max'];
    const zones = App.charts.stacked(weeks.map((w) => w.label),
      zoneNames.map((name, i) => ({ name, color: 'var(--z' + (i + 1) + ')', values: weeks.map((w) => hrs(w.zones[i])) })),
      { title: 'Время по зонам интенсивности, часов в неделю' });

    const last4 = weeks.slice(-4);
    const zt = [0, 0, 0, 0, 0];
    last4.forEach((w) => w.zones.forEach((v, i) => (zt[i] += v)));
    const ztot = zt.reduce((a, b) => a + b, 0);
    const share = (a, b) => (ztot ? Math.round((zt.slice(a, b).reduce((x, y) => x + y, 0) / ztot) * 100) : 0);
    const thisWeek = weeks[weeks.length - 1];
    const sum = (w) => w.sport.swim + w.sport.bike + w.sport.run;
    const fbc = { easy: 0, normal: 0, hard: 0 };
    const cutoff = D.addDays(D.today(), -27);
    s.log.forEach((l) => { if (l.date >= cutoff && fbc[l.feedback] != null) fbc[l.feedback]++; });

    const tile = (label, value, sub) => h('div', { class: 'tile' }, h('span', null, label), h('b', null, value), sub ? h('small', null, sub) : null);

    // ручная запись
    const mf = h('form', { class: 'card form manual', novalidate: true },
      h('h3', null, 'Добавить тренировку вручную'),
      h('div', { class: 'row5' },
        h('label', { class: 'field' }, h('span', { class: 'fl' }, 'Вид'), h('select', { name: 'sport' }, ['swim', 'bike', 'run'].map((k) => h('option', { value: k }, E.SPORTS[k].name)))),
        h('label', { class: 'field' }, h('span', { class: 'fl' }, 'Дата'), h('input', { type: 'date', name: 'date', value: D.today(), max: D.today() })),
        h('label', { class: 'field' }, h('span', { class: 'fl' }, 'Минут'), h('input', { type: 'number', name: 'min', min: 5, max: 600, placeholder: '60' })),
        h('label', { class: 'field' }, h('span', { class: 'fl' }, 'Основная зона'), h('select', { name: 'zone' }, [1, 2, 3, 4, 5].map((z) => h('option', { value: z, selected: z === 2 }, zname(z))))),
        h('label', { class: 'field' }, h('span', { class: 'fl' }, 'Ощущение'), h('select', { name: 'fb' }, Object.entries(E.FEEDBACK).map(([k, v]) => h('option', { value: k, selected: k === 'normal' }, v))))),
      h('div', { class: 'actions' }, h('button', { class: 'btn', type: 'submit' }, 'Добавить в журнал')));
    mf.addEventListener('submit', (ev) => {
      ev.preventDefault();
      const el = mf.elements;
      const min = +el.min.value;
      if (!min || min < 5 || !el.date.value) { toast('Укажите дату и длительность (от 5 минут).'); return; }
      const z = +el.zone.value;
      const zoneMin = [0, 0, 0, 0, 0]; zoneMin[z - 1] = min;
      const type = z >= 5 ? 'vo2' : z === 4 ? 'threshold' : z === 3 ? 'tempo' : z === 1 ? 'recovery' : 'endurance';
      s.log.push({ id: App.uid(), date: el.date.value, sport: el.sport.value, type, title: 'Ручная запись · ' + E.SPORTS[el.sport.value].name, minutes: min, zoneMin, sportMin: { [el.sport.value]: min }, feedback: el.fb.value, source: 'manual' });
      const msg = E.applyFeedback(s, { sport: el.sport.value, type }, el.fb.value);
      App.save();
      toast('Добавлено. ' + msg);
      render();
    });

    const rows = s.log.slice().sort((a, b) => (a.date < b.date ? 1 : a.date > b.date ? -1 : 0)).slice(0, 40);
    const journal = h('div', { class: 'card' }, h('h2', null, 'Журнал'),
      rows.length ? h('div', { class: 'tablewrap' }, h('table', { class: 'jtable' },
        h('thead', null, h('tr', null, ['Дата', 'Тренировка', 'Время', 'Зоны (мин)', 'Ощущение', ''].map((x) => h('th', null, x)))),
        h('tbody', null, rows.map((l) => h('tr', null,
          h('td', { class: 'num' }, D.short(l.date)),
          h('td', null, E.SPORTS[l.sport].icon + ' ' + l.title),
          h('td', { class: 'num' }, l.minutes + ' мин'),
          h('td', null, h('span', { class: 'mini-z' }, l.zoneMin.map((v, i) => (v >= 1 ? h('i', { class: 'z' + (i + 1), title: 'Z' + (i + 1) + ': ' + Math.round(v) + ' мин' }, Math.round(v)) : null)))),
          h('td', null, h('span', { class: 'fbtag ' + l.feedback }, E.FEEDBACK[l.feedback])),
          h('td', null, h('button', { class: 'btn sm ghost', 'aria-label': 'Удалить запись', title: 'Удалить', onclick: () => removeLog(l.id) }, '✕'))))))) : h('p', { class: 'muted' }, 'Пока пусто. Отмечайте выполненные тренировки в плане или добавьте запись вручную.'));

    return h('section', { class: 'view' },
      h('h1', null, 'Прогресс'),
      h('div', { class: 'tiles' },
        tile('Эта неделя', hrs(sum(thisWeek)).toFixed(1).replace('.', ',') + ' ч', thisWeek.count + ' трен.'),
        tile('Последние 4 недели', hrs(last4.reduce((a, w) => a + sum(w), 0)).toFixed(1).replace('.', ',') + ' ч', last4.reduce((a, w) => a + w.count, 0) + ' трен.'),
        tile('Интенсивность (4 нед.)', ztot ? share(0, 2) + ' / ' + share(2, 3) + ' / ' + share(3, 5) : '—', 'лёгкая / темп / тяжёлая, %'),
        tile('Самочувствие (4 нед.)', fbc.easy + ' · ' + fbc.normal + ' · ' + fbc.hard, 'легко · норм. · тяжело')),
      h('div', { class: 'charts' },
        h('div', { class: 'card' }, h('h2', null, 'Объём по видам спорта'), h('p', { class: 'muted' }, 'Часов в неделю, последние 8 недель'), volume),
        h('div', { class: 'card' }, h('h2', null, 'Интенсивность по зонам'), h('p', { class: 'muted' }, 'Часов в неделю в каждой зоне; около 80% — Z1–Z2'), zones)),
      journal, mf);
  }

  /* ---------- ВОПРОСЫ И ЧАТ ---------- */
  function viewCoach() {
    const s = App.state;
    const p = s.profile;
    const list = h('div', { class: 'chat-log', 'aria-live': 'polite' });
    const addMsg = (who, html, isHtml) => {
      const m = h('div', { class: 'msg ' + who });
      if (isHtml) m.innerHTML = html; else m.textContent = html;
      list.appendChild(m);
      list.scrollTop = list.scrollHeight;
      return m;
    };
    const ask = (text) => {
      text = text.trim();
      if (!text) return;
      addMsg('me', text);
      s.chat.push({ who: 'me', text });
      const typing = addMsg('bot', '…', false);
      typing.classList.add('typing');
      setTimeout(() => {
        const r = F.answer(text);
        typing.remove();
        addMsg('bot', r.html, true);
        s.chat.push({ who: 'bot', html: r.html });
        s.chat = s.chat.slice(-30);
        App.save();
      }, 350);
    };
    const about = p
      ? ', учитывая ваш профиль (' + p.sports.map((k) => E.SPORTS[k].name.toLowerCase()).join(', ') + '; цель — ' + E.GOALS[p.goal].toLowerCase() + ') и журнал тренировок.'
      : '. Заполните <a href="#profile">профиль</a>, и ответы станут персональными.';
    const intro = '<p>Привет! Я отвечаю на вопросы о выносливости, VO2max, зонах, восстановлении и питании' + about + '</p><p class="muted">Я работаю локально по базе знаний, а не как нейросеть; это не медицинская консультация.</p>';
    addMsg('bot', intro, true);
    s.chat.forEach((m) => (m.who === 'me' ? addMsg('me', m.text) : addMsg('bot', m.html, true)));

    list.addEventListener('click', (ev) => {
      const a = ev.target.closest('[data-ask]');
      if (a) { ev.preventDefault(); ask(a.dataset.ask); }
    });

    const input = h('input', { type: 'text', placeholder: 'Например: «Какой пульс в зоне 2?»', 'aria-label': 'Ваш вопрос', autocomplete: 'off', maxlength: 300 });
    const form = h('form', { class: 'chat-form', onsubmit: (ev) => { ev.preventDefault(); ask(input.value); input.value = ''; } }, input, h('button', { class: 'btn primary', type: 'submit' }, 'Спросить'));
    const sugg = h('div', { class: 'chips' }, F.SUGGEST.map((q) => h('button', { type: 'button', class: 'chip', onclick: () => ask(q) }, q)));

    const chat = h('div', { class: 'card chat' }, h('h2', null, 'AI-консультант'), list, sugg, form);

    // FAQ
    const faqList = h('div', { class: 'faq-list' });
    const drawFaq = () => {
      const q = ui.faq.q.toLowerCase().trim();
      const items = F.FAQ.filter((e) => (ui.faq.cat === 'Все' || e.cat === ui.faq.cat) && (!q || e.q.toLowerCase().includes(q) || e.kw.some((k) => k.includes(q))));
      faqList.replaceChildren(...(items.length ? items.map((e) => {
        const body = h('div', { class: 'faq-a' });
        const d = h('details', null, h('summary', null, h('span', { class: 'fc' }, e.cat), e.q), body);
        d.addEventListener('toggle', () => { if (d.open) body.innerHTML = e.a(F.ctx()); });
        return d;
      }) : [h('p', { class: 'muted' }, 'Ничего не найдено — задайте вопрос консультанту слева.')]));
    };
    const search = h('input', { type: 'search', placeholder: 'Поиск по вопросам', 'aria-label': 'Поиск по FAQ', value: ui.faq.q, oninput: (ev) => { ui.faq.q = ev.target.value; drawFaq(); } });
    const cats = h('div', { class: 'chips' }, ['Все'].concat(F.CATS).map((c) => h('button', { type: 'button', class: 'chip' + (c === ui.faq.cat ? ' on' : ''), onclick: (ev) => { ui.faq.cat = c; cats.querySelectorAll('.chip').forEach((b) => b.classList.toggle('on', b === ev.currentTarget)); drawFaq(); } }, c)));
    drawFaq();
    const faq = h('div', { class: 'card faq' }, h('h2', null, 'Частые вопросы'), search, cats, faqList);

    return h('section', { class: 'view two' }, chat, faq);
  }

  /* ---------- экраны без профиля ---------- */
  function loadDemo(target) {
    if (App.state.log.length && !confirm('Заменить ваши данные демонстрационными?')) return;
    E.seedDemo(App.state);
    App.save();
    toast('Загружен демо-профиль с историей за 8 недель.');
    location.hash = '#' + target;
    render();
  }

  const NEEDS_PROFILE = {
    plan: ['План на неделю', 'Недельный план строится по вашим видам спорта, доступным часам и цели.'],
    generator: ['Генератор тренировок', 'Чтобы подобрать зоны и сложность тренировки, нужны ваши базовые метрики.'],
    progress: ['Прогресс', 'Здесь появятся графики объёма и интенсивности и журнал тренировок.'],
  };

  function viewNeedsProfile(route) {
    const [title, text] = NEEDS_PROFILE[route];
    return h('section', { class: 'view' },
      h('h1', null, title),
      h('div', { class: 'card empty' },
        h('p', null, text),
        h('div', { class: 'actions center' },
          h('a', { class: 'btn primary', href: '#profile' }, 'Заполнить профиль'),
          h('button', { class: 'btn', type: 'button', onclick: () => loadDemo(route) }, 'Демо-профиль с историей'))));
  }

  /* ---------- роутинг ---------- */
  function render() {
    const app = document.getElementById('app');
    const hasProfile = !!App.state.profile;
    const home = hasProfile ? 'plan' : 'profile';
    let route = (location.hash || '#' + home).slice(1);
    if (!ROUTES.some((r) => r[0] === route)) route = home;
    const y = window.scrollY;
    const views = { plan: viewPlan, generator: viewGenerator, progress: viewProgress, coach: viewCoach, profile: viewProfile };
    const view = !hasProfile && NEEDS_PROFILE[route] ? viewNeedsProfile(route) : views[route]();
    app.replaceChildren(header(route), h('main', { class: 'wrap' }, view), h('footer', { class: 'foot' }, 'AeroTri · рекомендации общего характера, не заменяют консультацию врача и тренера.'));
    window.scrollTo(0, route === lastRoute ? y : 0);
    lastRoute = route;
  }
  let lastRoute = null;

  App.ui = { render };
  window.addEventListener('hashchange', render);
})();
