/* Тренировочный движок: зоны, генератор тренировок, недельный план, адаптация нагрузки. */
(function () {
  'use strict';
  const App = (window.App = window.App || {});
  const D = App.dates;
  const E = (App.engine = {});

  /* ---------- справочники ---------- */
  E.SPORTS = {
    swim: { name: 'Плавание', icon: '🏊' },
    bike: { name: 'Велоспорт', icon: '🚴' },
    run: { name: 'Бег', icon: '🏃' },
    brick: { name: 'Кирпич: вело + бег', icon: '🔁' },
  };
  E.LEVELS = { beginner: 'Начинающий', intermediate: 'Любитель', advanced: 'Опытный' };
  E.GOALS = { base: 'Базовая выносливость', vo2: 'Рост VO2max', race: 'Подготовка к старту' };
  E.TYPES = {
    endurance: 'Аэробная (Z2)',
    recovery: 'Восстановительная',
    tempo: 'Темповая',
    threshold: 'Пороговая',
    vo2: 'Интервалы VO2max',
    brick: 'Кирпич',
  };
  E.ZONES = {
    1: { name: 'Восстановление', rpe: '2 из 10 — очень легко' },
    2: { name: 'Аэробная база', rpe: '3–4 из 10 — можно говорить фразами' },
    3: { name: 'Темп', rpe: '5–6 из 10 — ритмично, речь рублена' },
    4: { name: 'Порог', rpe: '7 из 10 — тяжело, но ровно' },
    5: { name: 'VO2max', rpe: '8–9 из 10 — очень тяжело' },
  };
  E.FEEDBACK = { easy: 'Легко', normal: 'Нормально', hard: 'Тяжело' };

  const lvlIdx = (p) => ({ beginner: 0, intermediate: 1, advanced: 2 }[p.level] ?? 1);
  const clamp = (x, a, b) => Math.max(a, Math.min(b, x));
  const round5 = (m) => Math.round(m / 5) * 5;

  /* ---------- форматирование ---------- */
  E.fmtClock = (sec) => {
    sec = Math.round(sec);
    return Math.floor(sec / 60) + ':' + String(sec % 60).padStart(2, '0');
  };
  E.fmtDur = (sec) => {
    const m = Math.round(sec / 60);
    if (m < 60) return m + ' мин';
    const h = Math.floor(m / 60);
    const r = m % 60;
    return h + ' ч' + (r ? ' ' + String(r).padStart(2, '0') + ' мин' : '');
  };
  E.fmtHours = (sec) => (sec / 3600).toFixed(1).replace('.', ',') + ' ч';
  E.parseClock = (str) => {
    if (str == null) return null;
    str = String(str).trim().replace(',', '.');
    if (!str) return null;
    let m = str.match(/^(\d+)[:.](\d{2})$/);
    if (m) return +m[1] * 60 + +m[2];
    const f = parseFloat(str);
    return isNaN(f) ? null : Math.round(f * 60);
  };

  /* ---------- пульс и зоны ---------- */
  E.hrMax = (p) => p.hrMax || (p.age ? Math.round(208 - 0.7 * p.age) : 185);
  E.hrRest = (p) => p.hrRest || 60;

  // Пульс — по резерву ЧСС (Карвонен); мощность — % от FTP; темп — % от порогового темпа.
  const HR_PCT = [[0.5, 0.6], [0.6, 0.7], [0.7, 0.8], [0.8, 0.9], [0.9, 1.0]];
  const PW_PCT = [[0.45, 0.55], [0.56, 0.75], [0.76, 0.9], [0.91, 1.05], [1.06, 1.2]];
  const RUN_PACE = [[1.29, 1.45], [1.14, 1.29], [1.06, 1.14], [0.99, 1.06], [0.9, 0.99]];
  const SWIM_PACE = [[1.18, 1.35], [1.08, 1.18], [1.03, 1.08], [0.98, 1.03], [0.9, 0.98]];
  E.SWIM_HR_OFFSET = -8; // в воде пульс ниже на ~8 уд/мин

  E.targets = (p, sport, z) => {
    const i = z - 1;
    const max = E.hrMax(p);
    const rest = E.hrRest(p);
    const off = sport === 'swim' ? E.SWIM_HR_OFFSET : 0;
    const t = { z, rpe: E.ZONES[z].rpe, power: null, pace: null };
    t.hr = [
      Math.round(rest + HR_PCT[i][0] * (max - rest) + off),
      Math.round(rest + HR_PCT[i][1] * (max - rest) + off),
    ];
    if (sport === 'bike' && p.ftp) {
      t.power = [Math.round(p.ftp * PW_PCT[i][0]), Math.round(p.ftp * PW_PCT[i][1])];
    }
    if (sport === 'run' && p.runPace) {
      const a = p.runPace * RUN_PACE[i][0];
      const b = p.runPace * RUN_PACE[i][1];
      t.pace = { lo: Math.min(a, b), hi: Math.max(a, b), unit: '/км' };
    }
    if (sport === 'swim' && p.swimCss) {
      const a = p.swimCss * SWIM_PACE[i][0];
      const b = p.swimCss * SWIM_PACE[i][1];
      t.pace = { lo: Math.min(a, b), hi: Math.max(a, b), unit: '/100 м' };
    }
    return t;
  };

  // Оценка дистанции по длительности и темпу зоны (для плавания и бега).
  E.distance = (p, sport, z, sec) => {
    const t = E.targets(p, sport, z);
    if (!t.pace) return null;
    const mid = (t.pace.lo + t.pace.hi) / 2;
    if (sport === 'swim') {
      const m = Math.round(((sec / mid) * 100) / 25) * 25;
      return m >= 50 ? '≈ ' + m + ' м' : null;
    }
    const km = sec / mid;
    return km >= 0.2 ? '≈ ' + km.toFixed(1).replace('.', ',') + ' км' : null;
  };

  // Оценка VO2max по формуле Уса: 15,3 × ЧССмакс / ЧССпокоя.
  E.estimateVo2 = (hrMax, hrRest) => Math.round((15.3 * hrMax) / hrRest);

  /* ---------- структура тренировки ---------- */
  const steady = (sport, name, sec, zone, note) => ({ kind: 'steady', sport, name, sec: Math.round(sec), zone, note });
  const interval = (sport, name, set, workZone, restZone, note) => ({
    kind: 'interval', sport, name, note,
    sets: set.sets || 1, reps: set.reps, workSec: set.work, restSec: set.rest,
    setRestSec: set.setRest || 0, workZone, restZone,
  });
  const blockSec = (b) =>
    b.kind === 'steady' ? b.sec : b.sets * (b.reps * b.workSec + (b.reps - 1) * b.restSec) + (b.sets - 1) * b.setRestSec;

  E.zoneSec = (blocks) => {
    const z = [0, 0, 0, 0, 0];
    blocks.forEach((b) => {
      if (b.kind === 'steady') z[b.zone - 1] += b.sec;
      else {
        z[b.workZone - 1] += b.sets * b.reps * b.workSec;
        z[b.restZone - 1] += b.sets * (b.reps - 1) * b.restSec;
        z[0] += (b.sets - 1) * b.setRestSec;
      }
    });
    return z;
  };
  E.sportSec = (blocks) => {
    const s = {};
    blocks.forEach((b) => (s[b.sport] = (s[b.sport] || 0) + blockSec(b)));
    return s;
  };

  /* Прогрессии интервальных сессий. Индекс уровня растёт при отметке «легко». */
  const SETS = {
    vo2: [
      { sets: 2, reps: 8, work: 30, rest: 30, setRest: 240 }, // 2×(8×30/30 с)
      { reps: 5, work: 120, rest: 120 },
      { reps: 5, work: 180, rest: 180 }, // 5×3
      { reps: 4, work: 240, rest: 180 }, // 4×4
      { reps: 5, work: 240, rest: 180 },
      { reps: 6, work: 240, rest: 180 },
    ],
    tempo: [
      { reps: 2, work: 600, rest: 300 },
      { reps: 2, work: 900, rest: 300 },
      { reps: 3, work: 720, rest: 240 },
      { reps: 3, work: 900, rest: 300 },
      { reps: 2, work: 1500, rest: 300 },
    ],
    threshold: [
      { reps: 3, work: 360, rest: 180 },
      { reps: 3, work: 480, rest: 240 },
      { reps: 3, work: 600, rest: 300 },
      { reps: 4, work: 600, rest: 300 },
      { reps: 2, work: 1200, rest: 300 },
    ],
  };
  const WORK_ZONE = { vo2: 5, tempo: 3, threshold: 4 };
  const INT_NAME = { vo2: 'Интервалы VO2max', tempo: 'Темповые блоки', threshold: 'Пороговые интервалы' };
  const maxLevel = (type) => SETS[type].length - 1;

  const setLabel = (type, set) =>
    set.sets > 1
      ? set.sets + '×(' + set.reps + '×' + set.work + '/' + set.rest + ' с)'
      : set.reps + '×' + (set.work % 60 === 0 ? set.work / 60 + ' мин' : set.work + ' с');
  E.levelLabel = (type, lvl) => setLabel(type, SETS[type][clamp(lvl, 0, maxLevel(type))]);

  // В воде работа короче, паузы короче — иначе блоки по 15 мин неудобны.
  function swimSet(type, set) {
    if (set.sets > 1) return set;
    if (type === 'vo2') return { reps: set.reps, work: Math.min(set.work, 240), rest: Math.min(set.rest, 120) };
    const work = clamp(Math.round((set.work * 0.5) / 30) * 30, 120, 300);
    const reps = Math.max(3, Math.round((set.reps * set.work * 0.6) / work));
    return { reps, work, rest: 45 };
  }

  const WARM = { bike: 15, run: 15, swim: 14 };
  const COOL = { bike: 10, run: 10, swim: 8 };
  const BASE_MIN = { bike: [60, 90, 120], run: [40, 55, 70], swim: [30, 40, 50] };
  const LONG_MULT = { bike: 1.6, run: 1.4, swim: 1.2 };
  const FLOOR = { bike: 40, run: 25, swim: 20 };
  const MAX_MIN = { bike: 300, run: 150, swim: 75 };

  const WARM_NOTE = {
    bike: 'Лёгкая передача, каденс 90+. Последние минуты — чуть плотнее.',
    run: 'Начните с очень лёгкой трусцы, пульс должен расти постепенно.',
    swim: 'Свободным стилем + 4×50 м упражнений на технику (например, ловля воды, кулачки).',
  };
  const COOL_NOTE = {
    bike: 'Лёгкое кручение, дайте пульсу опуститься.',
    run: 'Трусца и ходьба, затем 5 минут растяжки.',
    swim: 'Плавно, любым стилем, 100–200 м.',
  };

  function hardWarmup(sport) {
    const w = WARM[sport] * 60;
    const open = { reps: 3, work: 30, rest: 60 }; // 3×30 с Z4 / 60 с лёгко = 210 с
    return [
      steady(sport, 'Разминка', w - 300 - 210, 1, WARM_NOTE[sport]),
      steady(sport, 'Прогрессия', 300, 2, 'Постепенно доведите пульс до зоны Z2.'),
      interval(sport, 'Подводящие ускорения', open, 4, 1, 'Короткие ускорения «подтягивают» дыхание перед основной частью.'),
    ];
  }
  const cooldown = (sport) => steady(sport, 'Заминка', COOL[sport] * 60, 1, COOL_NOTE[sport]);

  /* ---------- адаптация ---------- */
  E.ensureAdapt = (state, sport) => {
    if (!state.adapt[sport]) {
      const l = lvlIdx(state.profile);
      state.adapt[sport] = { factor: 1, vo2: l + 1, tempo: l, threshold: l, ok: {} };
    }
    return state.adapt[sport];
  };

  /* ---------- описания и советы ---------- */
  const INFO = {
    endurance: {
      effect: 'Развивает аэробную базу: больше капилляров и митохондрий, лучше окисление жиров, выше экономичность. Основной «кирпичик» выносливости — ценность в объёме, а не в скорости.',
      tips: ['Держите пульс строго в Z2 — лучше медленнее, чем быстрее.', 'Дыхание ровное, вы можете говорить фразами.', 'Пейте и ешьте по плану, если сессия дольше 90 минут.'],
    },
    recovery: {
      effect: 'Активное восстановление: улучшает кровоток и самочувствие без накопления усталости. Не засчитывайте скорость — это «разгрузка».',
      tips: ['Не поднимайтесь выше Z1, даже если хочется.', 'Подходит для дня после тяжёлой работы или длинной сессии.'],
    },
    tempo: {
      effect: 'Повышает устойчивость к утомлению в зоне Z3, развивает «рабочую» выносливость и экономичность на гоночной интенсивности для длинных стартов.',
      tips: ['Усилие ровное — первые минуты блока не должны быть быстрее последних.', 'В паузах дайте пульсу упасть до Z1.', 'Если на последнем повторе пульс выходит выше Z3 — снижайте интенсивность, а не длительность.'],
    },
    threshold: {
      effect: 'Сдвигает вверх пороговую мощность/темп: вы дольше держите высокую скорость без накопления лактата. Хорошо работает перед стартом на 1–3 часа.',
      tips: ['Работа «тяжело, но контролируемо» — разговаривать нельзя, но дыхание ритмичное.', 'Пауза — лёгкое движение, а не остановка.'],
    },
    vo2: {
      effect: 'Прямой стимул для VO2max: растёт ударный объём сердца и максимальная аэробная мощность. Интервалы 3–4 минуты удерживают пульс близко к максимуму максимально долго.',
      tips: [
        'Не стартуйте слишком резко: первая минута — ровное усилие, пульс выйдет на цель ко 2-й минуте.',
        'Пульс отстаёт от нагрузки на 60–90 с — ориентируйтесь на мощность/темп, пульс используйте как контроль.',
        'В паузе снижайте усилие до Z1 и пейте воду.',
        'Если последний повтор «разваливается» — завершите сессию, это нормально.',
      ],
    },
    brick: {
      effect: 'Тренирует переход вело → бег: привыкание к «ватным» ногам, смена ритма, экономичный бег на фоне усталости — ключевой навык триатлета.',
      tips: ['Сразу после слезания с велосипеда: короткий шаг, частота около 170–180 шагов/мин.', 'Первые 3–5 минут бега не гонитесь за темпом — ощущения нормализуются.', 'Отработайте питание и смену обуви как на старте.'],
    },
  };

  /* ---------- построение тренировки ---------- */
  function enduranceMinutes(p, sport, role, ctx, ad) {
    if (ctx.minutes) return ctx.minutes;
    let m = BASE_MIN[sport][lvlIdx(p)];
    if (role === 'L') m *= LONG_MULT[sport];
    if (role === 'R' || role === 'recovery') m *= 0.6;
    m *= ctx.volScale || 1;
    if (!ctx.baseline) m *= ad.factor * (ctx.deload ? 0.75 : 1);
    const floor = FLOOR[sport] * (role === 'R' ? 0.6 : 1);
    return round5(clamp(m, floor, MAX_MIN[sport]));
  }

  function finish(w) {
    w.totalSec = w.blocks.reduce((s, b) => s + blockSec(b), 0);
    w.zoneSec = E.zoneSec(w.blocks);
    w.sportSec = E.sportSec(w.blocks);
    return w;
  }

  E.buildWorkout = (state, spec, ctx) => {
    ctx = ctx || {};
    const p = state.profile;
    if (spec.sport === 'brick' || spec.type === 'brick') return buildBrick(state, spec, ctx);
    const sport = spec.sport;
    const ad = E.ensureAdapt(state, sport);
    let type = spec.type;
    let shift = spec.shift || 0;
    if (ctx.deload && !ctx.baseline) {
      if (type === 'vo2' || type === 'threshold') { type = 'tempo'; shift = -1; }
      else if (type === 'tempo') shift = -1;
    }
    const w = { sport, type, deload: !!(ctx.deload && !ctx.baseline), blocks: [] };
    w.effect = INFO[type].effect;
    w.tips = INFO[type].tips.slice();

    if (type === 'endurance' || type === 'recovery') {
      const role = type === 'recovery' ? 'R' : spec.role === 'L' ? 'L' : 'E';
      const total = enduranceMinutes(p, sport, role, ctx, ad) * 60;
      if (type === 'recovery') {
        w.title = 'Восстановительная — ' + E.SPORTS[sport].name.toLowerCase();
        w.blocks.push(steady(sport, 'Лёгкая активность', total, 1, 'Разговорный темп, пульс не выше Z1. Никакой борьбы за скорость.'));
      } else {
        w.title = (role === 'L' ? 'Длительная аэробная — ' : 'Аэробная — ') + E.SPORTS[sport].name.toLowerCase();
        const warm = 300;
        const cool = 300;
        w.blocks.push(steady(sport, 'Разминка', warm, 1, WARM_NOTE[sport]));
        w.blocks.push(steady(sport, 'Аэробная работа', total - warm - cool, 2, sport === 'swim' ? 'Отрезки 200–400 м с отдыхом 15–20 с или непрерывно, следите за техникой.' : 'Ровное усилие, пульс в Z2.'));
        w.blocks.push(steady(sport, 'Заминка', cool, 1, COOL_NOTE[sport]));
      }
      w.level = null;
      return finish(w);
    }

    // интервальные типы
    let lvl = clamp(ad[type] + shift, 0, maxLevel(type));
    const adapt = (set) => (sport === 'swim' ? swimSet(type, set) : set);
    const warm = hardWarmup(sport);
    const cool = cooldown(sport);
    let leftover = 0;
    if (ctx.minutes) {
      const avail = ctx.minutes * 60 - warm.reduce((s, b) => s + blockSec(b), 0) - blockSec(cool);
      let pick = 0;
      for (let l = lvl; l >= 0; l--) {
        const set = adapt(SETS[type][l]);
        const probe = interval(sport, '', set, WORK_ZONE[type], 1);
        if (blockSec(probe) <= avail) { pick = l; break; }
      }
      lvl = pick;
      leftover = avail - blockSec(interval(sport, '', adapt(SETS[type][lvl]), WORK_ZONE[type], 1));
    }
    const set = adapt(SETS[type][lvl]);
    const restNote = sport === 'bike' ? 'Лёгкое кручение.' : sport === 'run' ? 'Трусца или ходьба.' : 'Лёгкое плавание или отдых у бортика.';
    w.title = ({ vo2: 'VO2max ', tempo: 'Темп ', threshold: 'Порог ' })[type] + setLabel(type, set);
    w.blocks.push(...warm);
    w.blocks.push(interval(sport, INT_NAME[type], set, WORK_ZONE[type], 1, restNote));
    if (leftover >= 600) w.blocks.push(steady(sport, 'Аэробный добор', leftover, 2, 'Ровно в Z2 до заминки.'));
    w.blocks.push(cool);
    w.level = { type, index: lvl, max: maxLevel(type) };
    return finish(w);
  };

  function buildBrick(state, spec, ctx) {
    const p = state.profile;
    const l = lvlIdx(p);
    const adB = E.ensureAdapt(state, 'bike');
    const adR = E.ensureAdapt(state, 'run');
    const f = ctx.baseline ? [1, 1] : [adB.factor * (ctx.deload ? 0.75 : 1), adR.factor * (ctx.deload ? 0.75 : 1)];
    const vs = ctx.volScale || 1;
    const bikeMin = ctx.minutes ? Math.round(ctx.minutes * 0.7) : round5([40, 55, 75][l] * f[0] * vs);
    const runMin = ctx.minutes ? Math.max(10, Math.round(ctx.minutes * 0.3) - 5) : round5([15, 20, 30][l] * f[1] * vs);
    const bikeMain = bikeMin * 60 - 600;
    const w = { sport: 'brick', type: 'brick', blocks: [], deload: !!ctx.deload && !ctx.baseline };
    w.title = 'Кирпич: вело ' + bikeMin + ' + бег ' + (runMin + 5) + ' мин';
    w.blocks.push(steady('bike', 'Вело: разминка', 600, 1, WARM_NOTE.bike));
    w.blocks.push(steady('bike', 'Вело: аэробная часть', Math.round(bikeMain * 0.6), 2, 'Ровное усилие.'));
    w.blocks.push(steady('bike', 'Вело: гоночный темп', Math.round(bikeMain * 0.4), 3, 'Мощность стартового уровня, отработка питания.'));
    w.blocks.push(steady('run', 'Бег с велосипеда', 300, 2, 'Переход: короткий шаг, частота 170–180.'));
    w.blocks.push(steady('run', 'Бег: гоночный темп', Math.max(300, runMin * 60), 3, 'Ровно, без ускорения в конце.'));
    w.blocks.push(steady('run', 'Заминка', 300, 1, COOL_NOTE.run));
    w.effect = INFO.brick.effect;
    w.tips = INFO.brick.tips.slice();
    w.level = null;
    return finish(w);
  }

  /* ---------- применение обратной связи ---------- */
  E.applyFeedback = (state, workout, fb) => {
    const sports = workout.sport === 'brick' ? ['bike', 'run'] : [workout.sport];
    const parts = [];
    sports.forEach((sp) => {
      const a = E.ensureAdapt(state, sp);
      const before = a.factor;
      const type = workout.type;
      const hasLevel = !!SETS[type];
      const lvlBefore = hasLevel ? a[type] : null;
      if (fb === 'easy') {
        a.factor = clamp(a.factor * 1.06, 0.7, 1.25);
        if (hasLevel) a[type] = Math.min(maxLevel(type), a[type] + 1);
        a.ok[type] = 0;
      } else if (fb === 'hard') {
        a.factor = clamp(a.factor * 0.9, 0.7, 1.25);
        if (hasLevel) a[type] = Math.max(0, a[type] - 1);
        a.ok[type] = 0;
      } else {
        a.factor = clamp(a.factor * 1.02, 0.7, 1.25);
        a.ok[type] = (a.ok[type] || 0) + 1;
        if (hasLevel && a.ok[type] >= 2) { a[type] = Math.min(maxLevel(type), a[type] + 1); a.ok[type] = 0; }
      }
      const pct = Math.round((a.factor / before - 1) * 100);
      let t = E.SPORTS[sp].name + ': объём ' + (pct >= 0 ? '+' : '') + pct + '%';
      if (hasLevel && a[type] !== lvlBefore) t += ', ' + INT_NAME[type].toLowerCase() + ' ' + E.levelLabel(type, lvlBefore) + ' → ' + E.levelLabel(type, a[type]);
      parts.push(t);
    });
    return parts.join('; ');
  };

  /* ---------- недельный план ---------- */
  E.weekIndex = (p, ws) => Math.floor(D.diffDays(ws, p.startWeek) / 7);
  E.isDeload = (wi) => wi >= 0 && wi % 4 === 3;
  E.sessionsPerWeek = (h) => (h <= 3 ? 3 : h <= 5 ? 4 : h <= 7.5 ? 5 : h <= 10 ? 6 : 7);

  const PATTERNS = {
    3: [[1, 'H1'], [3, 'E'], [5, 'L']],
    4: [[1, 'H1'], [3, 'E'], [5, 'L'], [6, 'R']],
    5: [[0, 'R'], [1, 'H1'], [3, 'H2'], [5, 'L'], [6, 'E']],
    6: [[0, 'R'], [1, 'H1'], [2, 'E'], [3, 'H2'], [5, 'L'], [6, 'E']],
    7: [[0, 'R'], [1, 'H1'], [2, 'E'], [3, 'H2'], [4, 'E'], [5, 'L'], [6, 'E']],
  };

  function roleSpec(p, n, role, wi) {
    const hasBR = p.sports.includes('bike') && p.sports.includes('run');
    const adv = lvlIdx(p) >= 1;
    if (role === 'L') return { type: 'endurance', role: 'L' };
    if (role === 'E') return { type: 'endurance', role: 'E' };
    if (role === 'R') return { type: 'recovery', role: 'R' };
    if (role === 'H1') {
      if (p.goal === 'base') return { type: 'tempo', role };
      if (p.goal === 'vo2') return { type: 'vo2', role };
      return { type: wi % 2 === 0 ? 'vo2' : 'threshold', role };
    }
    // H2
    if (p.goal === 'base') return { type: 'endurance', role: 'E' };
    if (p.goal === 'vo2') return n >= 6 && adv ? { type: 'vo2', role, shift: -1 } : { type: 'tempo', role };
    return hasBR ? { type: 'brick', sport: 'brick', role } : { type: wi % 2 === 0 ? 'threshold' : 'tempo', role };
  }

  E.weekSpecs = (p, wi) => {
    const n = E.sessionsPerWeek(p.hours);
    const sports = ['swim', 'bike', 'run'].filter((s) => p.sports.includes(s));
    const longSport = sports.includes('bike') ? 'bike' : sports.includes('run') ? 'run' : 'swim';
    const cycle = sports.filter((s) => s !== longSport).concat(longSport);
    const off = ((wi % cycle.length) + cycle.length) % cycle.length;
    let k = 0;
    return PATTERNS[n].map(([day, role]) => {
      const r = roleSpec(p, n, role, wi);
      let sport = r.sport;
      if (!sport) sport = role === 'L' ? longSport : cycle[(off + k++) % cycle.length];
      return Object.assign({ day, sport }, r);
    });
  };

  E.ensureWeek = (state, ws) => {
    const p = state.profile;
    const cur = D.weekStart(D.today());
    let plan = state.plans[ws];
    if (plan && (plan.rev === p.rev || ws < cur)) return plan;
    if (!plan && ws < cur) return { rev: p.rev, sessions: [], virtual: true };
    const kept = plan ? plan.sessions.filter((s) => s.status !== 'planned' || s.role === 'custom') : [];
    const busy = new Set(kept.map((s) => s.day));
    const specs = ws < p.startWeek ? [] : E.weekSpecs(p, E.weekIndex(p, ws));
    const fromDay = ws === cur ? D.dayIndex(D.today()) : 0; // прошедшие дни текущей недели не планируем
    const fresh = specs.filter((s) => s.day >= fromDay && !busy.has(s.day)).map((s) => Object.assign({ id: App.uid(), status: 'planned' }, s));
    plan = { rev: p.rev, sessions: kept.concat(fresh).sort((a, b) => a.day - b.day) };
    state.plans[ws] = plan;
    return plan;
  };

  // Масштаб объёма: подгоняем «гибкие» (аэробные) сессии под доступные часы в неделю.
  E.weekScale = (state, ws) => {
    const p = state.profile;
    if (ws < p.startWeek) return 1;
    let fixed = 0;
    let flex = 0;
    E.weekSpecs(p, E.weekIndex(p, ws)).forEach((s) => {
      const w = E.buildWorkout(state, s, { baseline: true });
      if (w.type === 'endurance' || w.type === 'recovery') flex += w.totalSec;
      else fixed += w.totalSec;
    });
    if (!flex) return 1;
    return clamp((p.hours * 3600 - fixed) / flex, 0.5, 1.5);
  };

  E.workoutFor = (state, ws, session, scale) => {
    if (session.status === 'done' && session.snapshot) return session.snapshot;
    const p = state.profile;
    const wi = E.weekIndex(p, ws);
    const ctx = { volScale: scale, deload: E.isDeload(wi) };
    if (session.role === 'custom') ctx.minutes = session.minutes;
    if (session.role === 'custom') { ctx.volScale = 1; ctx.deload = false; }
    return E.buildWorkout(state, session, ctx);
  };

  /* ---------- журнал и статистика ---------- */
  E.makeLogEntry = (workout, date, fb, extra) =>
    Object.assign(
      {
        id: App.uid(), date, sport: workout.sport, type: workout.type, title: workout.title,
        minutes: Math.round(workout.totalSec / 60),
        zoneMin: workout.zoneSec.map((s) => s / 60),
        sportMin: Object.fromEntries(Object.entries(workout.sportSec).map(([k, v]) => [k, v / 60])),
        feedback: fb, source: 'plan',
      },
      extra || {}
    );

  E.weeklyStats = (state, n) => {
    const cur = D.weekStart(D.today());
    const out = [];
    for (let i = n - 1; i >= 0; i--) {
      const ws = D.addDays(cur, -7 * i);
      const we = D.addDays(ws, 6);
      const row = { ws, label: D.short(ws), sport: { swim: 0, bike: 0, run: 0 }, zones: [0, 0, 0, 0, 0], count: 0 };
      state.log.forEach((l) => {
        if (l.date < ws || l.date > we) return;
        row.count++;
        Object.entries(l.sportMin || {}).forEach(([k, v]) => { if (row.sport[k] != null) row.sport[k] += v; });
        (l.zoneMin || []).forEach((v, z) => (row.zones[z] += v));
      });
      out.push(row);
    }
    return out;
  };

  // Признаки накопленной усталости по журналу.
  E.fatigue = (state) => {
    const today = D.today();
    const from7 = D.addDays(today, -6);
    const last = state.log.filter((l) => l.date >= from7);
    const hard = last.filter((l) => l.feedback === 'hard').length;
    const min7 = last.reduce((s, l) => s + l.minutes, 0);
    let prev = 0;
    for (let i = 1; i <= 3; i++) {
      const a = D.addDays(today, -6 - 7 * i);
      const b = D.addDays(today, -7 * i);
      prev += state.log.filter((l) => l.date >= a && l.date <= b).reduce((s, l) => s + l.minutes, 0);
    }
    prev /= 3;
    const spike = prev > 0 && min7 > prev * 1.3;
    return { hard, min7, prevAvg: Math.round(prev), spike, warn: hard >= 2 || (hard >= 1 && spike) };
  };

  /* ---------- демо-данные ---------- */
  E.demoProfile = () => ({
    sports: ['swim', 'bike', 'run'], level: 'intermediate', hours: 8, goal: 'race',
    age: 34, hrRest: 52, hrMax: 188, ftp: 235, runPace: 295, swimCss: 102, vo2max: 52,
  });

  E.seedDemo = (state) => {
    const cur = D.weekStart(D.today());
    state.profile = Object.assign(E.demoProfile(), { rev: 1, startWeek: D.addDays(cur, -56) });
    state.adapt = {}; state.plans = {}; state.log = [];
    let seed = 7;
    const rnd = () => { seed = (seed * 9301 + 49297) % 233280; return seed / 233280; };
    for (let i = 8; i >= 1; i--) {
      const ws = D.addDays(cur, -7 * i);
      const wi = E.weekIndex(state.profile, ws);
      const specs = E.weekSpecs(state.profile, wi).map((s) => Object.assign({ id: App.uid(), status: 'planned' }, s));
      const plan = { rev: 1, sessions: specs };
      const scale = E.weekScale(state, ws, plan);
      specs.forEach((s) => {
        if (rnd() < 0.12) { s.status = 'skipped'; return; }
        const w = E.buildWorkout(state, s, { volScale: scale, deload: E.isDeload(wi) });
        const r = rnd();
        const fb = r < 0.18 ? 'easy' : r < 0.85 ? 'normal' : 'hard';
        const entry = E.makeLogEntry(w, D.addDays(ws, s.day), fb);
        s.snapshot = w; s.status = 'done'; s.logId = entry.id; s.feedback = fb;
        state.log.push(entry);
        E.applyFeedback(state, w, fb);
      });
      state.plans[ws] = plan;
    }
  };
})();
