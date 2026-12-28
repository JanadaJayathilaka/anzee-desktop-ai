/**
 * otp-modal.js
 * Enterprise Split-Card OTP Verification Component
 *
 * Requirements:
 * 1. Verify button dimmed & frozen; alive ONLY if all 6 buckets filled with numbers (0-9 only).
 * 2. Countdown begins at 15 Min 00 Seconds in green.
 *    When it reaches 00 00, zeros appear in red, and button dimmed and frozen.
 */
(function (global) {
    'use strict';

    var currentEmail = '';
    var onVerifiedCallback = null;
    var onCloseCallback = null;
    var countdownSeconds = 15 * 60; // 15 Min 00 Sec = 900 seconds
    var countdownTimer = null;
    var isExpired = false;

    // Ensure the modal HTML structure exists in DOM
    function ensureModalDom() {
        if (document.getElementById('otpModalBackdrop')) return;

        var modalHtml = `
        <div id="otpModalBackdrop" class="otp-modal-backdrop" role="dialog" aria-modal="true" aria-labelledby="otpModalTitle" style="display: none;">
            <div class="otp-modal-card">
                <!-- Left Column (Dark Navy) -->
                <div class="otp-left-panel">
                    <div class="otp-shield-icon" style="width: 44px; height: 44px; display: flex; align-items: center; justify-content: flex-start; margin-bottom: 24px;">
                        <svg width="36" height="36" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" style="width: 36px; height: 36px; max-width: 36px; max-height: 36px; color: #ffffff;">
                            <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"></path>
                            <path d="m9 12 2 2 4-4"></path>
                        </svg>
                    </div>
                    <h2 class="otp-left-title">Secure your<br>access</h2>
                    <p class="otp-left-desc">One quick check to confirm it's really you.</p>
                </div>

                <!-- Right Column (White) -->
                <div class="otp-right-panel">
                    <button type="button" id="otpCloseBtn" class="otp-close-btn" aria-label="Close" title="Close">&#10005;</button>

                    <div>
                        <h3 id="otpModalTitle" class="otp-right-title">Enter verification code</h3>
                        <p class="otp-sent-to-text">Sent to <strong id="otpTargetEmailDisplay">email@example.com</strong></p>

                        <!-- 6 Digit Buckets (Numbers 0-9 only) -->
                        <div id="otpDigitGroup" class="otp-digit-group">
                            <input type="text" maxlength="1" class="otp-digit-input" data-index="0" inputmode="numeric" pattern="[0-9]*" autocomplete="one-time-code" aria-label="Digit 1">
                            <input type="text" maxlength="1" class="otp-digit-input" data-index="1" inputmode="numeric" pattern="[0-9]*" aria-label="Digit 2">
                            <input type="text" maxlength="1" class="otp-digit-input" data-index="2" inputmode="numeric" pattern="[0-9]*" aria-label="Digit 3">
                            <input type="text" maxlength="1" class="otp-digit-input" data-index="3" inputmode="numeric" pattern="[0-9]*" aria-label="Digit 4">
                            <input type="text" maxlength="1" class="otp-digit-input" data-index="4" inputmode="numeric" pattern="[0-9]*" aria-label="Digit 5">
                            <input type="text" maxlength="1" class="otp-digit-input" data-index="5" inputmode="numeric" pattern="[0-9]*" aria-label="Digit 6">
                        </div>

                        <div id="otpStatusMsg" class="otp-status-msg"></div>

                        <!-- Verify Button (Dimmed & Frozen initially) -->
                        <button id="otpVerifyBtn" type="button" class="otp-verify-btn dimmed" disabled>
                            Verify
                        </button>
                    </div>

                    <!-- Footer Row: Resend & Countdown -->
                    <div class="otp-footer-row">
                        <button type="button" id="otpResendBtn" class="otp-resend-btn dimmed" disabled title="Please wait until the countdown ends to request a new code">
                            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round">
                                <path d="M21.5 2v6h-6M21.34 15.57a10 10 0 1 1-.57-8.38l5.67-5.67"></path>
                            </svg>
                            <span>Resend</span>
                        </button>

                        <div id="otpTimerDisplay" class="otp-countdown-display">
                            15 Min 00 Sec
                        </div>
                    </div>
                </div>
            </div>
        </div>`;

        var container = document.createElement('div');
        container.innerHTML = modalHtml;
        document.body.appendChild(container.firstElementChild);

        bindEvents();
    }

    function showStatus(msg, type) {
        var el = document.getElementById('otpStatusMsg');
        if (!el) return;
        if (!msg) {
            el.className = 'otp-status-msg';
            el.style.display = 'none';
            el.textContent = '';
            return;
        }
        el.className = 'otp-status-msg ' + (type || 'info');
        el.textContent = msg;
    }

    function formatTime(seconds) {
        if (seconds <= 0) {
            // When reaching 00 00, zeros appear in bold red
            return '<span style="color:#dc2626; font-weight:800;">00</span> Min <span style="color:#dc2626; font-weight:800;">00</span> Sec';
        }
        var m = Math.floor(seconds / 60);
        var s = seconds % 60;
        var sStr = s < 10 ? '0' + s : s;
        return m + ' Min ' + sStr + ' Sec';
    }

    function renderTimer() {
        var el = document.getElementById('otpTimerDisplay');
        if (!el) return;

        if (countdownSeconds > 0) {
            el.classList.remove('expired');
            el.style.color = '#16a34a'; // Green countdown
            el.innerHTML = formatTime(countdownSeconds);
        } else {
            el.classList.add('expired');
            el.style.color = '#dc2626'; // Red at 00 00
            el.innerHTML = formatTime(0);
        }
    }

    function checkOtpFilled() {
        var inputs = document.querySelectorAll('.otp-digit-input');
        var allFilled = true;
        for (var i = 0; i < inputs.length; i++) {
            var v = inputs[i].value;
            if (!v || !/^[0-9]$/.test(v)) {
                allFilled = false;
                break;
            }
        }

        var verifyBtn = document.getElementById('otpVerifyBtn');
        if (!verifyBtn) return;

        // Requirement 1 & 2:
        // Button will become alive ONLY if all 6 buckets are filled with numbers (0-9) AND not expired.
        // When timer reaches 00 00, button is dimmed and frozen.
        if (allFilled && !isExpired) {
            verifyBtn.disabled = false;
            verifyBtn.classList.remove('dimmed');
            verifyBtn.classList.add('alive');
        } else {
            verifyBtn.disabled = true;
            verifyBtn.classList.remove('alive');
            verifyBtn.classList.add('dimmed');
        }
    }

    // Dim and freeze the Resend button until countdown reaches 00 00
    function setResendButtonState(enabled) {
        var resendBtn = document.getElementById('otpResendBtn');
        if (!resendBtn) return;
        if (enabled) {
            resendBtn.disabled = false;
            resendBtn.classList.remove('dimmed');
            resendBtn.classList.add('alive');
            resendBtn.title = 'Click to request a new verification code';
        } else {
            resendBtn.disabled = true;
            resendBtn.classList.remove('alive');
            resendBtn.classList.add('dimmed');
            resendBtn.title = 'Please wait until the countdown ends to request a new code';
        }
    }

    function startTimer() {
        clearInterval(countdownTimer);
        countdownSeconds = 15 * 60; // 15 Min 00 Sec
        isExpired = false;
        renderTimer();
        checkOtpFilled();
        // Dim and freeze Resend button while countdown is active
        setResendButtonState(false);

        countdownTimer = setInterval(function () {
            countdownSeconds--;
            if (countdownSeconds <= 0) {
                clearInterval(countdownTimer);
                countdownSeconds = 0;
                isExpired = true;
                renderTimer();
                checkOtpFilled(); // Freezes and dims the Verify button
                setResendButtonState(true); // Countdown ended: Resend button becomes alive
                showStatus('Verification code expired. Please click Resend.', 'error');
            } else {
                renderTimer();
            }
        }, 1000);
    }

    function bindEvents() {
        var backdrop = document.getElementById('otpModalBackdrop');
        var closeBtn = document.getElementById('otpCloseBtn');
        var resendBtn = document.getElementById('otpResendBtn');
        var verifyBtn = document.getElementById('otpVerifyBtn');
        var inputs = document.querySelectorAll('.otp-digit-input');

        if (closeBtn) {
            closeBtn.addEventListener('click', function () {
                closeOtpModal();
                if (typeof onCloseCallback === 'function') onCloseCallback();
            });
        }

        // Prevent accidental backdrop closing so users don't lose verification state
        if (backdrop) {
            backdrop.addEventListener('click', function (e) {
                if (e.target === backdrop) {
                    // Clicking backdrop does not close
                }
            });
        }

        // Input bucket events
        inputs.forEach(function (input, idx) {
            // Strictly disallow any non-numeric characters before input is committed
            input.addEventListener('beforeinput', function (e) {
                if (e.data && !/^[0-9]$/.test(e.data)) {
                    e.preventDefault();
                }
            });

            input.addEventListener('keydown', function (e) {
                // Allow control/nav keys
                if (['Backspace', 'Tab', 'Delete', 'ArrowLeft', 'ArrowRight', 'Enter'].indexOf(e.key) !== -1) {
                    if (e.key === 'Backspace' && !this.value && idx > 0) {
                        inputs[idx - 1].focus();
                        inputs[idx - 1].value = '';
                        inputs[idx - 1].classList.remove('has-value');
                        checkOtpFilled();
                    } else if (e.key === 'ArrowLeft' && idx > 0) {
                        inputs[idx - 1].focus();
                    } else if (e.key === 'ArrowRight' && idx < inputs.length - 1) {
                        inputs[idx + 1].focus();
                    } else if (e.key === 'Enter') {
                        if (verifyBtn && !verifyBtn.disabled) {
                            verifyBtn.click();
                        }
                    }
                    return;
                }

                if (e.ctrlKey || e.metaKey) return;

                // Disallow any characters other than 0 through 9
                if (!/^[0-9]$/.test(e.key)) {
                    e.preventDefault();
                }
            });

            input.addEventListener('input', function () {
                // Sanitize strictly to single digit 0-9
                var digit = this.value.replace(/\D/g, '');
                this.value = digit ? digit.charAt(0) : '';

                if (this.value) {
                    this.classList.add('has-value');
                    if (idx < inputs.length - 1) {
                        inputs[idx + 1].focus();
                    }
                } else {
                    this.classList.remove('has-value');
                }
                checkOtpFilled();
            });

            input.addEventListener('paste', function (e) {
                e.preventDefault();
                var clipboard = (e.clipboardData || window.clipboardData).getData('text') || '';
                var digits = clipboard.replace(/\D/g, '').slice(0, 6);
                if (digits) {
                    for (var i = 0; i < inputs.length; i++) {
                        if (i < digits.length) {
                            inputs[i].value = digits.charAt(i);
                            inputs[i].classList.add('has-value');
                        } else {
                            inputs[i].value = '';
                            inputs[i].classList.remove('has-value');
                        }
                    }
                    var nextIndex = Math.min(digits.length, inputs.length - 1);
                    inputs[nextIndex].focus();
                    checkOtpFilled();
                    if (digits.length === 6 && !isExpired && verifyBtn && !verifyBtn.disabled) {
                        // All 6 digits pasted and active
                        verifyBtn.focus();
                    }
                }
            });
        });

        // Resend button (dimmed & frozen until countdown ends)
        if (resendBtn) {
            resendBtn.addEventListener('click', async function () {
                // Strictly disallow requesting multiple OTPs while countdown is running
                if (countdownSeconds > 0 && !isExpired) {
                    return;
                }
                if (!currentEmail) return;

                setResendButtonState(false);
                showStatus('Sending a new verification code...', 'info');

                try {
                    var res = await fetch('/api/license/send-otp', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({ email: currentEmail })
                    });
                    var data = await res.json().catch(function () { return null; });

                    if (!res.ok || !data || !data.success) {
                        throw new Error((data && data.error) ? data.error : 'Failed to send verification code.');
                    }

                    showStatus('✓ A new 6-digit code has been sent to your email.', 'success');
                    inputs.forEach(function (i) {
                        i.value = '';
                        i.classList.remove('has-value');
                    });
                    startTimer(); // Restarts 15:00 countdown and keeps Resend button dimmed & frozen
                    if (inputs[0]) inputs[0].focus();
                } catch (err) {
                    showStatus('Could not resend: ' + err.message, 'error');
                    if (isExpired) {
                        setResendButtonState(true);
                    }
                }
            });
        }

        // Verify button
        if (verifyBtn) {
            verifyBtn.addEventListener('click', async function () {
                if (isExpired) {
                    showStatus('Verification code expired. Please click Resend.', 'error');
                    return;
                }

                var code = Array.from(inputs).map(function (i) { return i.value.trim(); }).join('');
                if (code.length !== 6 || !/^\d{6}$/.test(code)) {
                    showStatus('Please enter all 6 digits.', 'error');
                    return;
                }

                verifyBtn.disabled = true;
                verifyBtn.classList.remove('alive');
                verifyBtn.classList.add('dimmed');
                verifyBtn.innerHTML = '<span class="otp-spinner"></span> Verifying...';
                showStatus('', '');

                try {
                    var res = await fetch('/api/license/verify-otp', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({ email: currentEmail, otp: code })
                    });
                    var data = await res.json().catch(function () { return null; });

                    if (!res.ok || !data || !data.verified) {
                        var group = document.getElementById('otpDigitGroup');
                        if (group) {
                            group.classList.add('shake');
                            setTimeout(function () { group.classList.remove('shake'); }, 400);
                        }
                        showStatus((data && data.error) ? data.error : 'Invalid or expired code. Please try again.', 'error');
                        verifyBtn.innerHTML = 'Verify';
                        checkOtpFilled();
                        return;
                    }

                    // Successful verification
                    showStatus('✓ Email verified successfully!', 'success');
                    verifyBtn.innerHTML = '✓ Verified';
                    clearInterval(countdownTimer);

                    setTimeout(function () {
                        closeOtpModal();
                        if (typeof onVerifiedCallback === 'function') {
                            onVerifiedCallback(data);
                        }
                    }, 500);

                } catch (err) {
                    showStatus('Verification error: ' + err.message, 'error');
                    verifyBtn.innerHTML = 'Verify';
                    checkOtpFilled();
                }
            });
        }
    }

    function openOtpModal(email, onVerified, onClose) {
        ensureModalDom();
        currentEmail = (email || '').trim();
        onVerifiedCallback = onVerified || null;
        onCloseCallback = onClose || null;

        var emailDisplay = document.getElementById('otpTargetEmailDisplay');
        if (emailDisplay) emailDisplay.textContent = currentEmail;

        showStatus('', '');

        var inputs = document.querySelectorAll('.otp-digit-input');
        inputs.forEach(function (input) {
            input.value = '';
            input.classList.remove('has-value');
        });

        var verifyBtn = document.getElementById('otpVerifyBtn');
        if (verifyBtn) {
            verifyBtn.innerHTML = 'Verify';
            verifyBtn.disabled = true;
            verifyBtn.classList.remove('alive');
            verifyBtn.classList.add('dimmed');
        }

        var backdrop = document.getElementById('otpModalBackdrop');
        if (backdrop) {
            backdrop.style.display = 'flex';
            setTimeout(function () { backdrop.classList.add('active'); }, 10);
        }

        startTimer();

        setTimeout(function () {
            if (inputs[0]) inputs[0].focus();
        }, 150);
    }

    function closeOtpModal() {
        clearInterval(countdownTimer);
        var backdrop = document.getElementById('otpModalBackdrop');
        if (backdrop) {
            backdrop.classList.remove('active');
            setTimeout(function () { backdrop.style.display = 'none'; }, 200);
        }
    }

    // Expose globals for application use
    global.OtpVerification = {
        open: openOtpModal,
        close: closeOtpModal,
        startTimer: startTimer
    };

    // Auto-initialize when DOM is ready
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', ensureModalDom);
    } else {
        ensureModalDom();
    }

})(window);
