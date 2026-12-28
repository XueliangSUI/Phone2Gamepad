// Cross-platform haptic feedback engine:
// - Android: Vibration API (with vendor prefix fallback + return-value check) + throttled PC game rumble
// - iOS 17.4+ Safari: Native Taptic Engine tap via in-viewport hidden <label for><input type="checkbox" switch>
window.P2GHaptics = (() => {
  const vibrateFn =
    (typeof navigator.vibrate === 'function' && navigator.vibrate.bind(navigator)) ||
    (typeof navigator.webkitVibrate === 'function' && navigator.webkitVibrate.bind(navigator)) ||
    (typeof navigator.mozVibrate === 'function' && navigator.mozVibrate.bind(navigator)) ||
    null;

  const hasVibrate = Boolean(vibrateFn);
  const isIOS = /iPad|iPhone|iPod/.test(navigator.userAgent) ||
    (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);

  const TAP_MS = { off: 0, light: 15, medium: 25, strong: 40 };
  const TRIGGER_MS = { off: 0, light: 20, medium: 32, strong: 48 };
  const STICK_MS = { off: 0, light: 10, medium: 14, strong: 22 };

  let iosSwitchLabel = null;
  let lastRumbleAt = 0;

  function ensureIosSwitch() {
    if (iosSwitchLabel) return iosSwitchLabel;
    const input = document.createElement('input');
    input.type = 'checkbox';
    input.id = 'p2g-ios-haptic-switch';
    input.setAttribute('switch', '');
    input.style.cssText = 'position:fixed;right:0;bottom:0;width:1px;height:1px;opacity:0.001;pointer-events:none;margin:0;';

    const label = document.createElement('label');
    label.htmlFor = input.id;
    label.style.cssText = 'position:fixed;right:0;bottom:0;width:1px;height:1px;opacity:0.001;pointer-events:none;overflow:hidden;';

    document.body.appendChild(input);
    document.body.appendChild(label);
    iosSwitchLabel = label;
    return label;
  }

  function triggerIosTaptic() {
    try {
      ensureIosSwitch().click();
      return true;
    } catch {
      return false;
    }
  }

  function callVibrate(pattern) {
    if (!vibrateFn) return false;
    try {
      const res = vibrateFn(pattern);
      return res !== false;
    } catch {
      return false;
    }
  }

  function tap(level = 'medium') {
    if (level === 'off') return;
    if (hasVibrate) {
      callVibrate(TAP_MS[level] || TAP_MS.medium);
    } else if (isIOS) {
      triggerIosTaptic();
    }
  }

  function triggerTap(level = 'medium') {
    if (level === 'off') return;
    if (hasVibrate) {
      callVibrate(TRIGGER_MS[level] || TRIGGER_MS.medium);
    } else if (isIOS) {
      triggerIosTaptic();
    }
  }

  function stickTap(level = 'medium') {
    if (level === 'off') return;
    if (hasVibrate) {
      callVibrate(STICK_MS[level] || STICK_MS.medium);
    } else if (isIOS) {
      triggerIosTaptic();
    }
  }

  function gameRumble(large, small, enabled = true) {
    if (!enabled) return;
    const strength = Math.max(large, small);

    if (strength < 12) {
      if (hasVibrate) callVibrate(0);
      lastRumbleAt = 0;
      return;
    }

    const now = performance.now();
    if (now - lastRumbleAt < 65) return;
    lastRumbleAt = now;

    if (hasVibrate) {
      if (large >= small) {
        const ms = Math.round(45 + (large / 255) * 165);
        callVibrate(ms);
      } else {
        const pulse = Math.round(20 + (small / 255) * 35);
        callVibrate([pulse, 18, pulse]);
      }
    }
  }

  function test(level = 'medium') {
    if (hasVibrate) {
      const base = TAP_MS[level] || TAP_MS.medium;
      const ok = callVibrate([base, 45, Math.round(base * 1.5)]);
      return ok ? 'vibrate_ok' : 'vibrate_blocked';
    }
    if (isIOS) {
      triggerIosTaptic();
      return 'ios_taptic';
    }
    return 'unsupported';
  }

  return {
    hasVibrate,
    isIOS,
    tap,
    triggerTap,
    stickTap,
    gameRumble,
    test,
  };
})();
