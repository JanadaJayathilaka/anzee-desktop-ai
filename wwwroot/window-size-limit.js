// window-size-limit.js — Enforces initial desktop window width around 1500px and a minimum width limit
(function () {
  'use strict';

  var MIN_WIDTH = 1200;
  var MIN_HEIGHT = 700;
  var TARGET_WIDTH = 1500;
  var TARGET_HEIGHT = 920;

  // 1. Inject CSS to ensure layout never collapses below MIN_WIDTH
  try {
    var style = document.createElement('style');
    style.id = 'anzee-window-size-limits';
    style.textContent = 'html, body { min-width: ' + MIN_WIDTH + 'px !important; }';
    if (document.head) {
      document.head.appendChild(style);
    } else {
      document.addEventListener('DOMContentLoaded', function () {
        document.head.appendChild(style);
      });
    }
  } catch (_) {}

  // 2. Programmatically enforce initial size and minimum bounds for standalone desktop app window
  function enforceWindowBounds(isInitial) {
    try {
      var currentW = window.outerWidth || window.innerWidth || 0;
      var currentH = window.outerHeight || window.innerHeight || 0;
      if (!currentW || !currentH) return;

      var maxAvailW = (window.screen && window.screen.availWidth) ? window.screen.availWidth : 1920;
      var maxAvailH = (window.screen && window.screen.availHeight) ? window.screen.availHeight : 1080;

      var targetW = currentW;
      var targetH = currentH;

      if (isInitial) {
        // Initially set app window to ~1500px width (bounded by available screen width)
        targetW = Math.min(TARGET_WIDTH, maxAvailW);
        targetH = Math.min(TARGET_HEIGHT, maxAvailH);
      } else {
        // Enforce minimum width
        var minW = Math.min(MIN_WIDTH, maxAvailW);
        var minH = Math.min(MIN_HEIGHT, maxAvailH);

        if (targetW < minW) targetW = minW;
        if (targetH < minH) targetH = minH;
      }

      if (targetW !== currentW || targetH !== currentH) {
        window.resizeTo(targetW, targetH);
      }
    } catch (_) {}
  }

  // Initial sizing on launch
  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', function () {
      enforceWindowBounds(true);
    });
  } else {
    enforceWindowBounds(true);
  }

  // Re-verify after full page load
  window.addEventListener('load', function () {
    setTimeout(function () {
      enforceWindowBounds(false);
    }, 150);
  });

  // Clamp on user window resize
  var resizeDebounce = null;
  window.addEventListener('resize', function () {
    clearTimeout(resizeDebounce);
    resizeDebounce = setTimeout(function () {
      enforceWindowBounds(false);
    }, 60);
  });
})();
