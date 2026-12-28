// register.js — Registration page logic for Anzee(R) AI Desktop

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

  var lastRegisterPingTime = 0;
  function ping() {
    lastRegisterPingTime = Date.now();
    fetch('/api/ping?tabId=' + encodeURIComponent(tabId), { method: 'POST' }).catch(function () { });
  }
  ping(); // immediate first ping
  setInterval(ping, 5000); // every 5 seconds

  document.addEventListener("visibilitychange", function () {
    if (document.visibilityState === "visible") ping();
  });
  window.addEventListener("focus", ping);

  function notifyRegisterDisconnect() {
    navigator.sendBeacon("/api/client-disconnected?tabId=" + encodeURIComponent(tabId));
  }
  window.addEventListener("pagehide", notifyRegisterDisconnect);
  window.addEventListener("beforeunload", notifyRegisterDisconnect);

  const form = document.getElementById('registerForm');
  const submitBtn = document.getElementById('submitBtn');
  const statusMsg = document.getElementById('statusMsg');

  // Restrict Cell Phone to digits only
  const cellPhoneInput = document.getElementById('cellPhone');
  if (cellPhoneInput) {
    cellPhoneInput.addEventListener('input', function () {
      this.value = this.value.replace(/\D/g, '');
    });
  }

  // Capitalize fields on entry: first alpha character and first alpha character after a space
  function capitalizeInput(val) {
    var result = '';
    var foundFirstAlpha = false;
    var afterSpace = false;
    for (var i = 0; i < val.length; i++) {
      var char = val.charAt(i);
      var isAlpha = char.toLowerCase() !== char.toUpperCase();
      if (isAlpha) {
        if (!foundFirstAlpha) {
          char = char.toUpperCase();
          foundFirstAlpha = true;
          afterSpace = false;
        } else if (afterSpace) {
          char = char.toUpperCase();
          afterSpace = false;
        }
      } else if (char === ' ') {
        afterSpace = true;
      }
      result += char;
    }
    return result;
  }

  const fieldsToCapitalize = ['firstName', 'lastName', 'fullName'];

  fieldsToCapitalize.forEach(id => {
    const el = document.getElementById(id);
    if (el) {
      el.addEventListener('input', function () {
        try {
          const start = this.selectionStart;
          const end = this.selectionEnd;
          this.value = capitalizeInput(this.value);
          if (start !== null && end !== null) {
            this.setSelectionRange(start, end);
          }
        } catch (e) {
          this.value = capitalizeInput(this.value);
        }
      });
    }
  });


  /**
   * Show a status message below the form.
   * @param {string} text  Message text
   * @param {'success'|'error'} type
   */
  function showStatus(text, type) {
    statusMsg.textContent = text;
    statusMsg.className = 'status-msg ' + (type === 'success' ? 'status-success' : 'status-error');
    statusMsg.style.display = 'block';
  }

  /** Set the submit button to a loading state. */
  function setLoading(loading) {
    submitBtn.disabled = loading;
    submitBtn.innerHTML = loading
      ? '<span class="spinner"></span>Registering…'
      : 'Register & Continue to Payment';
  }

  form.addEventListener('submit', async function (e) {
    e.preventDefault();
    statusMsg.style.display = 'none';

    const name = document.getElementById('fullName').value.trim();
    const cellPhone = document.getElementById('cellPhone').value.trim();
    const email = document.getElementById('email').value.trim();
    const altEmail = document.getElementById('altEmail').value.trim();
    const phone = document.getElementById('phone').value.trim();
    const altPhone = document.getElementById('altPhone').value.trim();

    // Client-side validation
    if (!name) { showStatus('Please enter your full name.', 'error'); return; }
    if (!cellPhone) {
      showStatus('A cell phone number is required', 'error');
      return;
    }
    if (cellPhone.length < 10) {
      showStatus('Number entered is too short', 'error');
      return;
    }
    if (cellPhone.length > 14) {
      showStatus('Number entered is too long', 'error');
      return;
    }
    if (!/^\d+$/.test(cellPhone)) {
      showStatus('Cell phone number must contain digits 0 thru 9 only', 'error');
      return;
    }
    if (!email || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) {
      showStatus('Please enter a valid email address.', 'error');
      return;
    }
    if (altEmail && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(altEmail)) {
      showStatus('Please enter a valid alternate email address.', 'error');
      return;
    }
    if (!phone) { showStatus('Please enter your phone number.', 'error'); return; }

    setLoading(true);

    try {
      const res = await fetch('/api/license/register', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          name: name,
          email: email,
          optEmail: altEmail || null,
          contactNum: phone,
          optContactNum: altPhone || null
        })
      });

      const data = await res.json();

      if (!res.ok || !data.success) {
        showStatus(data.error || data.title || 'Registration failed. Please try again.', 'error');
        setLoading(false);
        return;
      }

      // Store email for subsequent pages
      sessionStorage.setItem('anzee_email', email);
      sessionStorage.setItem('anzee_name', name);

      // If the server returned the unlock key directly, show it prominently
      if (data.unlockKey) {
        showUnlockKey(data.unlockKey, data.message || 'Unlock key retrieved!');
        sessionStorage.setItem('anzee_unlock_key', data.unlockKey);
        setLoading(false);
        return; // Don't auto-redirect
      }

      showStatus('✓ ' + (data.message || 'Success! Redirecting…'), 'success');

      // Brief pause so the user sees the success state
      setTimeout(function () {
        window.location.href = data.redirect || '/payment.html';
      }, 900);

    } catch (err) {
      console.error('Registration error:', err);
      showStatus('A network error occurred. Please check your connection and try again.', 'error');
      setLoading(false);
    }
  });

  // ---------------------------------------------------------------
  // Show unlock key on-screen (when already registered)
  // ---------------------------------------------------------------
  function showUnlockKey(key, message) {
    submitBtn.disabled = true;

    // Build key display UI
    const container = form.parentElement;
    const keyBox = document.createElement('div');
    keyBox.innerHTML = `
      <div style="background:rgba(16,185,129,0.08);border:1px solid rgba(16,185,129,0.25);border-radius:12px;padding:20px 24px;text-align:center;margin-top:16px;">
        <p style="color:#34d399;font-size:13px;font-weight:600;margin-bottom:10px;">✓ ${message}</p>
        <p style="color:#94a3b8;font-size:12px;margin-bottom:12px;">Your unlock key — copy it now and keep it safe:</p>
        <div style="background:#0a0f1e;border:2px solid #1d4ed8;border-radius:10px;padding:16px 12px;cursor:pointer;"
             id="keyDisplay" title="Click to copy">
          <span style="font-family:'Courier New',monospace;font-size:20px;font-weight:700;color:#60a5fa;letter-spacing:4px;">${key}</span>
        </div>
        <p id="copyHint" style="color:#475569;font-size:11px;margin-top:8px;">Click the key to copy to clipboard</p>
        <button onclick="window.location.href='/activate.html'"
                style="margin-top:16px;background:linear-gradient(135deg,#1d4ed8,#1e40af);color:#fff;border:none;border-radius:8px;padding:12px 28px;font-size:14px;font-weight:600;font-family:'Montserrat',sans-serif;cursor:pointer;">
          Continue to Activation →
        </button>
      </div>`;

    // Insert after form
    form.insertAdjacentElement('afterend', keyBox);

    // Copy-to-clipboard
    const display = keyBox.querySelector('#keyDisplay');
    const hint = keyBox.querySelector('#copyHint');
    display.addEventListener('click', function () {
      navigator.clipboard.writeText(key).then(function () {
        hint.textContent = '✓ Copied to clipboard!';
        hint.style.color = '#34d399';
        setTimeout(function () {
          hint.textContent = 'Click the key to copy to clipboard';
          hint.style.color = '#475569';
        }, 2000);
      });
    });
  }

})();
