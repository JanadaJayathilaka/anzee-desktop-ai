// payment.js v2.0 — Dynamic Invoice population + Stripe/Mock Pay support
(function () {
  'use strict';

  // ── Keepalive ping ──
  var tabId = sessionStorage.getItem('tabId');
  if (!tabId) {
    tabId = Math.random().toString(36).substring(2, 15) + Math.random().toString(36).substring(2, 15);
    sessionStorage.setItem('tabId', tabId);
  }
  var lastPaymentPingTime = 0;
  function sendPaymentPing() {
    lastPaymentPingTime = Date.now();
    fetch('/api/ping?tabId=' + encodeURIComponent(tabId), { method: 'POST' }).catch(function () { });
  }
  sendPaymentPing(); // Immediate ping on page load
  setInterval(sendPaymentPing, 5000);

  document.addEventListener('visibilitychange', function () {
    if (document.visibilityState === 'visible') sendPaymentPing();
  });
  window.addEventListener('focus', sendPaymentPing);

  var isNavigatingToPayment = false;
  function sendPaymentDisconnect() {
    if (isNavigatingToPayment) {
      return;
    }
    navigator.sendBeacon('/api/client-disconnected?tabId=' + encodeURIComponent(tabId));
  }
  window.addEventListener('pagehide', sendPaymentDisconnect);
  window.addEventListener('beforeunload', sendPaymentDisconnect);

  // ── Invoice date ──
  const now = new Date();
  const dateDisplays = [
    document.getElementById('invoiceDateDisplay')
  ];
  dateDisplays.forEach(el => {
    if (el) {
      // Show as 2026/04/11 or standard locale
      el.textContent = now.getFullYear() + '/' +
        String(now.getMonth() + 1).padStart(2, '0') + '/' +
        String(now.getDate()).padStart(2, '0');
    }
  });

  // ── Read IDs from URL params or sessionStorage ──
  const params = new URLSearchParams(window.location.search);
  const tCusId = params.get('cusId') || sessionStorage.getItem('anzee_tCusId') || 'RUMEOO';
  const tOrderId = params.get('orderId') || sessionStorage.getItem('anzee_tOrderId') || '5GFYMLM9';

  setText('cusIdDisplay', tCusId || '—');
  setText('orderIdDisplay', tOrderId || '—');

  const invoiceId = 'IN' + (tOrderId.startsWith('OD') ? tOrderId.substring(2) : tOrderId);
  const orderId = tOrderId.startsWith('OD') ? tOrderId : 'OD' + tOrderId;
  setText('invoiceIdDisplay', invoiceId);
  setText('invoiceOrderIdDisplay', orderId);

  // ── Read registration data ──
  const raw = sessionStorage.getItem('anzee_regData') || localStorage.getItem('anzee_regData');
  let regData = null;

  if (raw) {
    try {
      regData = JSON.parse(raw);
    } catch (e) {
      console.warn('Could not parse regData:', e);
    }
  }

  // Fallback to default mockup data if empty
  if (!regData) {
    regData = {
      fName: "Nimal",
      lName: "Perera",
      email: "lakvindujayathilaka@gmail.com",
      phone: "0774716737",
      country: "Sri Lanka",
      zip: "12530",
      street1: "Horana Road",
      street2: "",
      city: "Bandaragama",
      qty: "1",
      engines: "2",
      promo: "",
      os: "Windows"
    };
  }

  const engines = parseInt(regData.engines) || 2;
  const storedEmail = regData.email || 'lakvindujayathilaka@gmail.com';
  const storedName = (regData.fName || '') + ' ' + (regData.lName || '') || 'Nimal Perera';

  // Populate column 2 form fields (disabled)
  setVal('emailField', regData.email);
  setVal('cellPhone', regData.phone);
  setVal('firstName', regData.fName);
  setVal('lastName', regData.lName);
  setVal('addressCountry', regData.country);
  setVal('postalCode', regData.zip);
  setVal('streetLine1', regData.street1);
  setVal('streetLine2', regData.street2);
  setVal('city', regData.city);
  setVal('quantityOrdered', regData.qty || '1');
  setVal('aiEnginesNos', engines);
  setVal('promoCode', regData.promo);
  setVal('operatingSystem', regData.os);

  // Populate column 4 invoice header details
  setText('invoiceBillName', storedName);
  setText('invoiceBillPhone', regData.phone ? '📞 ' + regData.phone : '');
  setText('invoiceBillEmail', regData.email || '—');

  // Format Address block:
  const addressParts = [];
  if (regData.street1) addressParts.push(regData.street1);
  const cityZipCountry = [regData.city, regData.zip, regData.country].filter(Boolean).join(', ');
  if (cityZipCountry) addressParts.push(cityZipCountry);

  const addressEl = document.getElementById('invoiceBillAddress');
  if (addressEl) {
    addressEl.innerHTML = addressParts.map(part => `<div>${part}</div>`).join('');
  }

  // ── Calculate Costs with California Sales Tax (9.25%) ──
  const engineCost = engines * 1.99;
  const subtotal = 19.99 + engineCost;
  const taxRate = 0.0925; // 9.25% Sales Tax California
  const taxAmount = subtotal * taxRate;
  const total = subtotal + taxAmount;

  // ── Populate tables ──
  const orderTableBody = document.getElementById('orderInfoTableBody');
  if (orderTableBody) {
    orderTableBody.innerHTML = `
      <tr class="border-b border-slate-100 text-slate-700 font-medium">
        <td class="py-3">78564 Desktop AI App</td>
        <td class="py-3 text-center">1</td>
        <td class="py-3 text-right">19.99</td>
        <td class="py-3 text-right">19.99</td>
      </tr>
      <tr class="border-b border-slate-100 text-slate-700 font-medium">
        <td class="py-3">34352 Private AI Engines</td>
        <td class="py-3 text-center">${engines}</td>
        <td class="py-3 text-right">1.99</td>
        <td class="py-3 text-right">${engineCost.toFixed(2)}</td>
      </tr>
    `;
  }

  const invoiceTableBody = document.getElementById('invoiceTableBody');
  if (invoiceTableBody) {
    invoiceTableBody.innerHTML = `
      <tr class="border-b border-slate-100 text-slate-700 font-medium">
        <td class="py-2">78564 Desktop AI App</td>
        <td class="py-2 text-center">1</td>
        <td class="py-2 text-right">19.99</td>
        <td class="py-2 text-right">19.99</td>
      </tr>
      <tr class="border-b border-slate-100 text-slate-700 font-medium">
        <td class="py-2">34352 Private AI Engines</td>
        <td class="py-2 text-center">${engines}</td>
        <td class="py-2 text-right">1.99</td>
        <td class="py-2 text-right">${engineCost.toFixed(2)}</td>
      </tr>
    `;
  }

  setText('invoiceSubtotal', '$' + subtotal.toFixed(2));
  setText('invoiceTax', '$' + taxAmount.toFixed(2));
  setText('invoiceTotal', '$' + total.toFixed(2));

  // Populate sent email message
  setText('invoiceSentEmail', storedEmail.toUpperCase());

  // Format Date and Time in US Pacific Style: 01/07/2026, 13:44:18
  const pad = (num) => String(num).padStart(2, '0');
  const formattedTime = pad(now.getMonth() + 1) + '/' + pad(now.getDate()) + '/' + now.getFullYear() + ', ' +
    pad(now.getHours()) + ':' + pad(now.getMinutes()) + ':' + pad(now.getSeconds());
  setText('invoiceSentTime', formattedTime);

  // ── Error handler ──
  const errorParam = params.get('error');
  if (errorParam) {
    let msg = 'An error occurred during payment. Please try again.';
    if (errorParam === 'PaymentNotCompleted') msg = 'Payment was not completed. Please try again.';
    if (errorParam === 'ServerError') msg = 'Server error during checkout. Please contact support.';
    showStatus(msg, 'error');
  }

  // ── Button actions ──
  const leaveBtn = document.getElementById('leaveBtn');
  if (leaveBtn) {
    leaveBtn.addEventListener('click', function () {
      window.location.href = '/register.html';
    });
  }

  const printBtn = document.getElementById('printBtn');
  if (printBtn) {
    printBtn.addEventListener('click', function () {
      window.print();
    });
  }

  // ── Handle Payment ──
  const payNowBtn = document.getElementById('payNowBtn');
  if (payNowBtn) {
    payNowBtn.addEventListener('click', async function () {
      const statusMsg = document.getElementById('statusMsg');
      if (statusMsg) statusMsg.style.display = 'none';

      if (!storedEmail) {
        showStatus('Session expired. Please go back and fill in the registration form again.', 'error');
        return;
      }

      const payMethodEl = document.querySelector('input[name="payMethod"]:checked');
      const payMethod = payMethodEl ? payMethodEl.value : 'mock';

      payNowBtn.disabled = true;
      payNowBtn.innerHTML = '<span class="spinner"></span>Processing…';

      if (payMethod === 'stripe') {
        // Stripe payment redirection
        try {
          var invTotalEl = document.getElementById('invTotal');
          var totalText = invTotalEl ? invTotalEl.textContent : '49.99';
          var parsedTotal = parseFloat(totalText.replace(/[^0-9.]/g, '')) || 49.99;
          var amountCents = Math.round(parsedTotal * 100);

          const res = await fetch('/api/payment/create-stripe-session', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
              email: storedEmail,
              name: storedName || 'Customer',
              amount: amountCents,
              qty: parseInt(regData.qty) || 1,
              aiEnginesNos: engines,
              successUrl: window.location.origin + '/payment-success.html',
              cancelUrl: window.location.origin + '/payment.html'
            })
          });

          const data = await res.json();
          if (!res.ok || !data.checkoutUrl) {
            throw new Error(data.error || data.title || 'Failed to initiate payment.');
          }
          if (data.sessionId) {
            sessionStorage.setItem('anzee_sessionId', data.sessionId);
            try { localStorage.setItem('anzee_sessionId', data.sessionId); } catch (e) { }
          }

          showStatus('Redirecting to Stripe checkout…', 'success');
          isNavigatingToPayment = true;
          window.location.href = data.checkoutUrl;

        } catch (err) {
          payNowBtn.disabled = false;
          payNowBtn.textContent = 'Pay Anzee';
          showStatus(err.message || 'Network error. Please try again.', 'error');
        }
      } else {
        // Mock payment process
        try {
          const res = await fetch('/api/payment/process', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
              name: storedName || 'Customer',
              email: storedEmail,
              cardHolderName: storedName || 'Customer',
              cardLast4: '4242',
              expiry: '12/30',
              cvv: '123'
            })
          });

          const data = await res.json();
          if (!res.ok || !data.success) {
            throw new Error(data.error || data.message || 'Mock payment processing failed.');
          }




          showStatus('Payment successful! Redirecting…', 'success');
          window.location.href = '/payment-success.html';

        } catch (err) {
          payNowBtn.disabled = false;
          payNowBtn.textContent = 'Pay Anzee';
          showStatus(err.message || 'Error processing payment.', 'error');
        }
      }
    });
  }

  // ── Helpers ──
  function setText(id, val) {
    const el = document.getElementById(id);
    if (el) el.textContent = val;
  }

  // Set input field value
  function setVal(id, val) {
    const el = document.getElementById(id);
    if (el) el.value = val || '';
  }

  function showStatus(text, type) {
    const statusMsg = document.getElementById('statusMsg');
    if (statusMsg) {
      statusMsg.textContent = text;
      statusMsg.className = 'status-msg ' + (type === 'success' ? 'status-success' : 'status-error');
      statusMsg.style.display = 'block';
    }
  }

})();
