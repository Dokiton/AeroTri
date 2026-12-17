/* Хранилище состояния (localStorage) и утилиты дат. Всё живёт в браузере пользователя. */
(function () {
  'use strict';
  const App = (window.App = window.App || {});
  const KEY = 'aerotri.v1';

  /* ---------- даты (локальные, формат YYYY-MM-DD) ---------- */
  const D = (App.dates = {});
  const pad = (n) => (n < 10 ? '0' + n : '' + n);
  D.iso = (d) => d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate());
  D.parse = (s) => {
    const p = s.split('-');
    return new Date(+p[0], +p[1] - 1, +p[2]);
  };
  D.today = () => D.iso(new Date());
  D.addDays = (s, n) => {
    const d = D.parse(s);
    d.setDate(d.getDate() + n);
    return D.iso(d);
  };
  D.dayIndex = (s) => (D.parse(s).getDay() + 6) % 7; // Пн = 0
  D.weekStart = (s) => D.addDays(s, -D.dayIndex(s));
  D.diffDays = (a, b) => Math.round((D.parse(a) - D.parse(b)) / 86400000);
  D.WD = ['Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб', 'Вс'];
  D.WD_FULL = ['Понедельник', 'Вторник', 'Среда', 'Четверг', 'Пятница', 'Суббота', 'Воскресенье'];
  const MONTHS = ['янв', 'фев', 'мар', 'апр', 'мая', 'июн', 'июл', 'авг', 'сен', 'окт', 'ноя', 'дек'];
  D.short = (s) => {
    const d = D.parse(s);
    return d.getDate() + ' ' + MONTHS[d.getMonth()];
  };

  /* ---------- состояние ---------- */
  const defaults = () => ({
    profile: null, // см. profile view
    adapt: {}, // адаптация нагрузки по видам спорта
    plans: {}, // недельные планы по ключу «понедельник недели»
    log: [], // журнал выполненных тренировок
    chat: [], // последние сообщения консультанта
  });

  function load() {
    try {
      if (typeof localStorage !== 'undefined') {
        const raw = localStorage.getItem(KEY);
        if (raw) return Object.assign(defaults(), JSON.parse(raw));
      }
    } catch (e) {
      /* повреждённые данные — начинаем с чистого листа */
    }
    return defaults();
  }

  App.state = load();
  App.save = () => {
    try {
      if (typeof localStorage !== 'undefined') localStorage.setItem(KEY, JSON.stringify(App.state));
    } catch (e) {
      /* квота или приватный режим */
    }
  };
  App.replaceState = (obj) => {
    App.state = Object.assign(defaults(), obj);
    App.save();
  };
  App.resetState = () => App.replaceState(defaults());
  App.uid = () => Math.random().toString(36).slice(2, 9) + Date.now().toString(36).slice(-3);
})();
