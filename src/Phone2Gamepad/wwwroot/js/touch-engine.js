// Multi-touch PointerEvent engine with strict pointerId isolation,
// floating/fixed joystick support, deadzone, LT/RT toggle mode,
// minimum 45ms press latch (so ultra-quick taps are never dropped by 60Hz games or Wi-Fi coalescing),
// and local haptics.
window.P2GTouchEngine = (() => {
  const { BUTTONS } = window.P2GProtocol;
  const MIN_TAP_HOLD_MS = 25;

  const state = {
    buttons: 0,
    lt: 0,
    rt: 0,
    lx: 0,
    ly: 0,
    rx: 0,
    ry: 0,
  };

  let options = {
    stickMode: 'floating', // 'floating' | 'fixed'
    deadzone: 0.08,
    ltToggle: false,
    rtToggle: false,
    hapticsLevel: 'medium', // 'off' | 'light' | 'medium' | 'strong'
  };

  const activePointers = new Map();       // pointerId -> { type, ... }
  const buttonCounts = new Map();         // buttonBit -> count of fingers holding it
  const buttonDownTime = new Map();       // buttonBit -> performance.now()
  const buttonReleaseTimers = new Map();  // buttonBit -> timeoutId
  const triggerDownTime = { lt: 0, rt: 0 };
  const triggerReleaseTimers = { lt: null, rt: null };
  const triggerToggleState = { lt: false, rt: false };
  const activeStickPointer = { left: null, right: null };

  let onChangeCallback = null;

  function vibrateTap() {
    window.P2GHaptics.tap(options.hapticsLevel);
  }

  function vibrateTrigger() {
    window.P2GHaptics.triggerTap(options.hapticsLevel);
  }

  function notifyChange(isUrgent = true) {
    if (onChangeCallback) onChangeCallback(state, isUrgent);
  }

  function commitButtonRelease(bit, el) {
    buttonReleaseTimers.delete(bit);
    if ((buttonCounts.get(bit) || 0) > 0) return;
    state.buttons &= ~bit;
    if (el) el.classList.remove('pressed');
    notifyChange();
  }

  function setButtonPressed(bit, isDown, el) {
    const prev = buttonCounts.get(bit) || 0;
    const next = isDown ? prev + 1 : Math.max(0, prev - 1);
    buttonCounts.set(bit, next);

    if (isDown) {
      const pending = buttonReleaseTimers.get(bit);
      if (pending) {
        clearTimeout(pending);
        buttonReleaseTimers.delete(bit);
      }
      if (prev === 0) {
        buttonDownTime.set(bit, performance.now());
        vibrateTap();
      }
      state.buttons |= bit;
      if (el) el.classList.add('pressed');
      notifyChange();
    } else if (next === 0) {
      const elapsed = performance.now() - (buttonDownTime.get(bit) || 0);
      const remaining = MIN_TAP_HOLD_MS - elapsed;
      if (remaining > 2) {
        const timerId = setTimeout(() => commitButtonRelease(bit, el), remaining);
        buttonReleaseTimers.set(bit, timerId);
      } else {
        commitButtonRelease(bit, el);
      }
    }
  }

  function applyTriggerVisual(side) {
    const el = document.getElementById(side === 'lt' ? 'ctrl-lt' : 'ctrl-rt');
    if (!el) return;
    const isToggleMode = side === 'lt' ? options.ltToggle : options.rtToggle;
    el.classList.toggle('toggle-enabled', isToggleMode);
    el.classList.toggle('toggled-on', isToggleMode && triggerToggleState[side]);
    el.classList.toggle('pressed', state[side] > 0);
  }

  function applyDeadzone(nx, ny) {
    const mag = Math.hypot(nx, ny);
    const dz = options.deadzone;
    if (mag < dz) return { x: 0, y: 0 };
    const clampedMag = Math.min(1, mag);
    const rescaled = (clampedMag - dz) / (1 - dz);
    const ratio = rescaled / mag;
    return { x: nx * ratio, y: ny * ratio };
  }

  function updateStick(side, clientX, clientY, centerX, centerY, maxRadius) {
    const dx = clientX - centerX;
    const dy = clientY - centerY;
    const dist = Math.hypot(dx, dy);
    const clampedDist = Math.min(dist, maxRadius);
    const angle = Math.atan2(dy, dx);
    const offsetX = Math.cos(angle) * clampedDist;
    const offsetY = Math.sin(angle) * clampedDist;

    const knob = document.getElementById(side === 'left' ? 'knob-left' : 'knob-right');
    if (knob) {
      knob.style.transform = `translate(calc(-50% + ${offsetX}px), calc(-50% + ${offsetY}px))`;
    }

    // XInput Y axis is positive UP, screen Y is positive DOWN -> negate Y
    const { x, y } = applyDeadzone(offsetX / maxRadius, -offsetY / maxRadius);
    if (side === 'left') {
      state.lx = x;
      state.ly = y;
    } else {
      state.rx = x;
      state.ry = y;
    }
    notifyChange(false);
  }

  function resetStick(side) {
    activeStickPointer[side] = null;
    const ctrl = document.getElementById(side === 'left' ? 'ctrl-lstick' : 'ctrl-rstick');
    const knob = document.getElementById(side === 'left' ? 'knob-left' : 'knob-right');
    if (ctrl) ctrl.classList.remove('active');
    if (knob) knob.style.transform = 'translate(-50%, -50%)';
    if (options.stickMode === 'floating') {
      window.P2GLayoutEditor.applyControlLayout(side === 'left' ? 'lstick' : 'rstick');
    }

    if (side === 'left') {
      state.lx = 0;
      state.ly = 0;
    } else {
      state.rx = 0;
      state.ry = 0;
    }
    notifyChange();
  }

  function startStick(side, e, isFloatingTouch) {
    if (activeStickPointer[side] !== null) return false;
    const ctrl = document.getElementById(side === 'left' ? 'ctrl-lstick' : 'ctrl-rstick');
    if (!ctrl || ctrl.classList.contains('hidden-in-play')) return false;

    activeStickPointer[side] = e.pointerId;
    ctrl.classList.add('active');

    let centerX, centerY;
    const rect = ctrl.getBoundingClientRect();
    const maxRadius = Math.max(36, rect.width * 0.38);

    if (isFloatingTouch && options.stickMode === 'floating') {
      centerX = e.clientX;
      centerY = e.clientY;
      ctrl.style.left = `${(centerX / window.innerWidth) * 100}%`;
      ctrl.style.top = `${(centerY / window.innerHeight) * 100}%`;
    } else {
      centerX = rect.left + rect.width / 2;
      centerY = rect.top + rect.height / 2;
    }

    activePointers.set(e.pointerId, {
      type: 'stick',
      side,
      centerX,
      centerY,
      maxRadius,
    });

    window.P2GHaptics.stickTap(options.hapticsLevel);
    updateStick(side, e.clientX, e.clientY, centerX, centerY, maxRadius);
    return true;
  }

  // Expanded invisible hit-area for ABXY and D-Pad: keeps visual size unchanged,
  // but catches slightly off-center taps within ~24px and picks the nearest button.
  function findNearestClusterButton(clientX, clientY) {
    const EXTRA_PAD = 24;
    const clusters = ['ctrl-abxy', 'ctrl-dpad'];

    let bestBtn = null;
    let bestDist = Infinity;

    for (const id of clusters) {
      const container = document.getElementById(id);
      if (!container || container.classList.contains('hidden-in-play')) continue;

      const box = container.getBoundingClientRect();
      if (
        clientX < box.left - EXTRA_PAD ||
        clientX > box.right + EXTRA_PAD ||
        clientY < box.top - EXTRA_PAD ||
        clientY > box.bottom + EXTRA_PAD
      ) {
        continue;
      }

      const buttons = container.querySelectorAll('[data-btn]');
      for (const btn of buttons) {
        const r = btn.getBoundingClientRect();
        const cx = r.left + r.width / 2;
        const cy = r.top + r.height / 2;
        const maxReach = Math.max(r.width, r.height) / 2 + EXTRA_PAD;
        const dist = Math.hypot(clientX - cx, clientY - cy);
        if (dist <= maxReach && dist < bestDist) {
          bestDist = dist;
          bestBtn = btn;
        }
      }
    }

    return bestBtn;
  }

  function handlePointerDown(e) {
    if (window.P2GLayoutEditor.isEditing()) return;
    window.P2GWakeLock.kickOnGesture();

    // 1. Check direct button elements or expanded ABXY / D-Pad hit zone
    const btnEl = e.target.closest('[data-btn]') || findNearestClusterButton(e.clientX, e.clientY);
    if (btnEl) {
      e.preventDefault();
      const key = btnEl.dataset.btn;
      const bit = BUTTONS[key];
      if (bit) {
        activePointers.set(e.pointerId, { type: 'button', bit, el: btnEl });
        setButtonPressed(bit, true, btnEl);
      }
      return;
    }

    // 2. Check LT/RT trigger elements
    const trigEl = e.target.closest('[data-trigger]');
    if (trigEl) {
      e.preventDefault();
      const side = trigEl.dataset.trigger; // 'lt' or 'rt'
      const isToggle = side === 'lt' ? options.ltToggle : options.rtToggle;
      vibrateTrigger();

      if (isToggle) {
        triggerToggleState[side] = !triggerToggleState[side];
        state[side] = triggerToggleState[side] ? 255 : 0;
        applyTriggerVisual(side);
        notifyChange();
      } else {
        if (triggerReleaseTimers[side]) {
          clearTimeout(triggerReleaseTimers[side]);
          triggerReleaseTimers[side] = null;
        }
        triggerDownTime[side] = performance.now();
        activePointers.set(e.pointerId, { type: 'trigger', side });
        state[side] = 255;
        applyTriggerVisual(side);
        notifyChange();
      }
      return;
    }

    // 3. Check direct stick pad touch
    const stickEl = e.target.closest('[data-stick]');
    if (stickEl) {
      e.preventDefault();
      startStick(stickEl.dataset.stick, e, options.stickMode === 'floating');
      return;
    }

    // 4. Check floating stick zone touch
    const zoneEl = e.target.closest('.float-zone');
    if (zoneEl && options.stickMode === 'floating') {
      e.preventDefault();
      const side = zoneEl.classList.contains('left') ? 'left' : 'right';
      startStick(side, e, true);
    }
  }

  function handlePointerMove(e) {
    const info = activePointers.get(e.pointerId);
    if (!info) return;
    if (info.type === 'stick') {
      e.preventDefault();
      updateStick(info.side, e.clientX, e.clientY, info.centerX, info.centerY, info.maxRadius);
    }
  }

  function releasePointer(e) {
    const info = activePointers.get(e.pointerId);
    if (!info) return;
    activePointers.delete(e.pointerId);

    if (info.type === 'button') {
      setButtonPressed(info.bit, false, info.el);
    } else if (info.type === 'trigger') {
      const side = info.side;
      const isToggle = side === 'lt' ? options.ltToggle : options.rtToggle;
      if (!isToggle) {
        const elapsed = performance.now() - (triggerDownTime[side] || 0);
        const remaining = MIN_TAP_HOLD_MS - elapsed;
        if (remaining > 2) {
          triggerReleaseTimers[side] = setTimeout(() => {
            triggerReleaseTimers[side] = null;
            state[side] = 0;
            applyTriggerVisual(side);
            notifyChange();
          }, remaining);
        } else {
          state[side] = 0;
          applyTriggerVisual(side);
          notifyChange();
        }
      }
    } else if (info.type === 'stick') {
      resetStick(info.side);
    }
  }

  function resetAll() {
    buttonReleaseTimers.forEach((id) => clearTimeout(id));
    buttonReleaseTimers.clear();
    if (triggerReleaseTimers.lt) { clearTimeout(triggerReleaseTimers.lt); triggerReleaseTimers.lt = null; }
    if (triggerReleaseTimers.rt) { clearTimeout(triggerReleaseTimers.rt); triggerReleaseTimers.rt = null; }
    activePointers.clear();
    buttonCounts.clear();
    triggerToggleState.lt = false;
    triggerToggleState.rt = false;
    state.buttons = 0;
    state.lt = 0;
    state.rt = 0;
    resetStick('left');
    resetStick('right');
    document.querySelectorAll('.pressed').forEach((el) => el.classList.remove('pressed'));
    applyTriggerVisual('lt');
    applyTriggerVisual('rt');
    notifyChange();
  }

  function setOptions(next) {
    options = { ...options, ...next };
    if (!options.ltToggle && triggerToggleState.lt) {
      triggerToggleState.lt = false;
      state.lt = 0;
    }
    if (!options.rtToggle && triggerToggleState.rt) {
      triggerToggleState.rt = false;
      state.rt = 0;
    }
    applyTriggerVisual('lt');
    applyTriggerVisual('rt');
    notifyChange();
  }

  function init(onChange) {
    onChangeCallback = onChange;
    const stage = document.getElementById('gamepad-stage');
    // Prevent iOS/Android double-tap zoom or delayed tap handling on the gamepad stage
    stage.addEventListener('touchstart', (e) => {
      if (!window.P2GLayoutEditor.isEditing()) e.preventDefault();
    }, { passive: false });
    stage.addEventListener('pointerdown', handlePointerDown, { passive: false });
    window.addEventListener('pointermove', handlePointerMove, { passive: false });
    window.addEventListener('pointerup', releasePointer);
    window.addEventListener('pointercancel', releasePointer);
    window.addEventListener('blur', resetAll);
    document.addEventListener('visibilitychange', () => {
      if (document.hidden) resetAll();
    });

    applyTriggerVisual('lt');
    applyTriggerVisual('rt');
  }

  return {
    init,
    setOptions,
    getState: () => state,
    resetAll,
  };
})();
