// activate.js — Activation page logic for Anzee Private AI

(function () {
  'use strict';

  // ---------------------------------------------------------------
  // Keepalive ping — prevents the server watchdog from closing the
  // app while the user is on this licensing page.
  // ---------------------------------------------------------------
  var tabId = sessionStorage.getItem('tabId');
  if (!tabId) {
    tabId = Math.random().toString(36).substring(2, 15) + Math.random().toString(36).substring(2, 15);
    sessionStorage.setItem('tabId', tabId);
  }

  (function startPing() {
    function ping() {
      fetch('/api/ping?tabId=' + encodeURIComponent(tabId), { method: 'POST' }).catch(function () {});
    }
    ping();
    setInterval(ping, 8000);
  })();

  window.addEventListener("unload", function () {
    navigator.sendBeacon("/api/client-disconnected?tabId=" + encodeURIComponent(tabId));
  });

  // ---------------------------------------------------------------
  // DOM refs
  // ---------------------------------------------------------------
  const form      = document.getElementById('activateForm');
  const submitBtn = document.getElementById('submitBtn');
  const statusMsg = document.getElementById('statusMsg');
  const keyInput  = document.getElementById('unlockKey');
  const emailHint = document.getElementById('emailHint');
  const emailHintBox = document.getElementById('emailHintBox');

  // ---------------------------------------------------------------
  // Populate email hint from sessionStorage
  // ---------------------------------------------------------------
  const storedEmail = sessionStorage.getItem('anzee_email');
  if (storedEmail) {
    if (emailHint) emailHint.textContent = storedEmail;
    if (emailHintBox) emailHintBox.style.display = 'flex';
  }

  // Auto-fill is disabled for security (key is sent only to email)

  // ---------------------------------------------------------------
  // Key input: auto-insert dashes at positions 6, 13, 20
  // Allowed chars: A-Z, 0-9, dash
  // Target format: XXXXXX-XXXXXX-XXXXXX-XXXXXX  (29 chars with dashes)
  // ---------------------------------------------------------------
  keyInput.addEventListener('input', function (e) {
    // Strip everything except alphanumeric
    let raw = this.value.replace(/[^A-Z0-9a-z]/gi, '').toUpperCase().slice(0, 24);

    // Re-insert dashes every 6 chars
    let formatted = raw.replace(/(.{6})/g, '$1-').replace(/-$/, '');

    this.value = formatted;
  });

  // Allow paste — normalise on paste
  keyInput.addEventListener('paste', function (e) {
    e.preventDefault();
    const pasted = (e.clipboardData || window.clipboardData).getData('text');
    let raw = pasted.replace(/[^A-Z0-9a-z]/gi, '').toUpperCase().slice(0, 24);
    let formatted = raw.replace(/(.{6})/g, '$1-').replace(/-$/, '');
    this.value = formatted;
  });

  // ---------------------------------------------------------------
  // Helpers
  // ---------------------------------------------------------------
  function showStatus(text, type) {
    statusMsg.textContent = text;
    statusMsg.className = 'status-msg ' + (type === 'success' ? 'status-success' : 'status-error');
    if (type === 'success') statusMsg.classList.add('success-pop');
    statusMsg.style.display = 'block';
  }

  function setLoading(loading) {
    submitBtn.disabled  = loading;
    keyInput.disabled   = loading;
    submitBtn.innerHTML = loading
      ? '<span class="spinner"></span>Activating…'
      : 'Unlock & Enter App';
  }

  // ---------------------------------------------------------------
  // Form submission
  // ---------------------------------------------------------------
  form.addEventListener('submit', async function (e) {
    e.preventDefault();
    statusMsg.style.display = 'none';

    const rawKey = keyInput.value.trim();

    // Validate format: 4 groups of 6, separated by dashes
    const keyPattern = /^[A-Z0-9]{6}-[A-Z0-9]{6}-[A-Z0-9]{6}-[A-Z0-9]{6}$/;
    if (!keyPattern.test(rawKey)) {
      showStatus('Please enter a complete unlock key in the format XXXXXX-XXXXXX-XXXXXX-XXXXXX.', 'error');
      return;
    }

    setLoading(true);

    try {
      const res = await fetch('/api/license/activate', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ unlockKey: rawKey })
      });

      const data = await res.json();

      if (!res.ok || !data.success) {
        showStatus('❌ ' + (data.error || data.title || 'Activation failed. Check your key and try again.'), 'error');
        setLoading(false);
        return;
      }

      // Success!
      submitBtn.disabled = true;
      keyInput.disabled  = true;
      showStatus('✅ License activated! Starting Anzee Private AI…', 'success');

      // Clear session storage — activation complete
      sessionStorage.removeItem('anzee_email');
      sessionStorage.removeItem('anzee_name');

      // Redirect to main app after a short celebratory pause
      setTimeout(function () {
        window.location.href = data.redirect || '/';
      }, 1800);

    } catch (err) {
      console.error('Activation error:', err);
      showStatus('A network error occurred. Please check your connection and try again.', 'error');
      setLoading(false);
    }
  });

})();
