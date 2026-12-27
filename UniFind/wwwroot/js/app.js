/* UniFind — shared page behaviour (theme, toasts, cards, menus). */
(function () {
  'use strict';

  var toastContainer = document.getElementById('toast-container');

  function showToast(message, kind) {
    if (!toastContainer || !message) return;
    var el = document.createElement('div');
    var tone = kind === 'error'
      ? 'border-dark-error/50 bg-dark-error-container text-dark-on-error-container'
      : 'border-dark-primary/40 bg-dark-surface-container-high text-dark-on-surface';
    el.className = 'toast-pop pointer-events-auto flex items-center gap-gutter-sm px-gutter-md py-gutter-sm rounded-lg border shadow-2xl font-label text-label-lg ' + tone;
    var icon = document.createElement('span');
    icon.className = 'material-symbols-outlined text-title-md';
    icon.setAttribute('aria-hidden', 'true');
    icon.textContent = kind === 'error' ? 'error' : 'check_circle';
    var text = document.createElement('span');
    text.textContent = String(message);
    el.append(icon, text);
    toastContainer.appendChild(el);
    setTimeout(function () {
      el.style.opacity = '0';
      el.style.transition = 'opacity 200ms ease';
      setTimeout(function () { el.remove(); }, 220);
    }, 2600);
  }
  window.showToast = showToast;

  /* ---- Theme ---- */
  var themeBtn = document.getElementById('theme-toggle');
  function applyTheme(isDark) {
    document.documentElement.classList.toggle('dark', isDark);
    if (themeBtn) {
      var icon = themeBtn.querySelector('.material-symbols-outlined');
      if (icon) icon.textContent = isDark ? 'light_mode' : 'dark_mode';
      themeBtn.setAttribute('aria-pressed', String(isDark));
    }
  }
  applyTheme(document.documentElement.classList.contains('dark'));
  if (themeBtn) {
    themeBtn.addEventListener('click', function () {
      var next = !document.documentElement.classList.contains('dark');
      applyTheme(next);
      try { localStorage.setItem('unifind-theme', next ? 'dark' : 'light'); } catch (e) { }
    });
  }

  /* ---- Toast buttons ---- */
  document.querySelectorAll('[data-toast]').forEach(function (el) {
    el.addEventListener('click', function (e) {
      if (el.tagName === 'A') e.preventDefault();
      showToast(el.getAttribute('data-toast'));
    });
  });

  /* ---- Spotlight cards ---- */
  document.querySelectorAll('.spotlight-card').forEach(function (card) {
    card.addEventListener('mousemove', function (e) {
      var rect = card.getBoundingClientRect();
      card.style.setProperty('--mx', ((e.clientX - rect.left) / rect.width) * 100 + '%');
      card.style.setProperty('--my', ((e.clientY - rect.top) / rect.height) * 100 + '%');
    });
  });

  /* ---- Close account menus on outside click ---- */
  document.addEventListener('click', function (e) {
    document.querySelectorAll('details[open]').forEach(function (d) {
      if (!d.contains(e.target)) d.removeAttribute('open');
    });
  });

  /* ---- Prevent double submits ---- */
  document.querySelectorAll('form').forEach(function (form) {
    form.addEventListener('submit', function () {
      if (form.checkValidity && !form.checkValidity()) return;
      var btn = form.querySelector('button[type="submit"]');
      if (btn && !btn.disabled) {
        setTimeout(function () { btn.disabled = true; btn.classList.add('opacity-60'); }, 0);
      }
    });
  });

  /* ---- Auto dismiss flash messages ---- */
  document.querySelectorAll('main > [role="status"], main > [role="alert"]').forEach(function (node) {
    setTimeout(function () {
      node.style.transition = 'opacity 300ms ease';
      node.style.opacity = '0';
      setTimeout(function () { node.remove(); }, 320);
    }, 6000);
  });
})();
