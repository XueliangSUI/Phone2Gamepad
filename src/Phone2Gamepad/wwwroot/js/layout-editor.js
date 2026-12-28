// Visual layout editor with drag-to-move, scale, opacity, visibility, and localStorage presets.
window.P2GLayoutEditor = (() => {
  const STORAGE_KEY = 'p2g_layouts_v1';

  const PRESETS = {
    default: {
      lt:     { x: 11, y: 15, scale: 1.0, opacity: 0.95, visible: true },
      lb:     { x: 23, y: 15, scale: 1.0, opacity: 0.95, visible: true },
      rb:     { x: 77, y: 15, scale: 1.0, opacity: 0.95, visible: true },
      rt:     { x: 89, y: 15, scale: 1.0, opacity: 0.95, visible: true },
      lstick: { x: 17, y: 55, scale: 1.0, opacity: 0.95, visible: true },
      dpad:   { x: 32, y: 77, scale: 0.9, opacity: 0.90, visible: true },
      abxy:   { x: 84, y: 50, scale: 1.0, opacity: 0.95, visible: true },
      rstick: { x: 67, y: 74, scale: 0.95, opacity: 0.95, visible: true },
      back:   { x: 43, y: 20, scale: 0.95, opacity: 0.85, visible: true },
      start:  { x: 57, y: 20, scale: 0.95, opacity: 0.85, visible: true },
      l3:     { x: 31, y: 38, scale: 0.9, opacity: 0.80, visible: true },
      r3:     { x: 69, y: 38, scale: 0.9, opacity: 0.80, visible: true },
    },
    ittakes2: {
      lt:     { x: 11, y: 16, scale: 1.1, opacity: 0.95, visible: true },
      lb:     { x: 24, y: 16, scale: 1.0, opacity: 0.95, visible: true },
      rb:     { x: 76, y: 16, scale: 1.0, opacity: 0.95, visible: true },
      rt:     { x: 89, y: 16, scale: 1.1, opacity: 0.95, visible: true },
      lstick: { x: 18, y: 60, scale: 1.1, opacity: 0.95, visible: true },
      dpad:   { x: 34, y: 82, scale: 0.75, opacity: 0.65, visible: true },
      abxy:   { x: 84, y: 54, scale: 1.1, opacity: 0.95, visible: true },
      rstick: { x: 65, y: 74, scale: 1.05, opacity: 0.95, visible: true },
      back:   { x: 44, y: 16, scale: 0.85, opacity: 0.75, visible: true },
      start:  { x: 56, y: 16, scale: 0.85, opacity: 0.75, visible: true },
      l3:     { x: 32, y: 40, scale: 0.9, opacity: 0.80, visible: true },
      r3:     { x: 68, y: 40, scale: 0.9, opacity: 0.80, visible: true },
    },
    claw4: {
      lt:     { x: 12, y: 20, scale: 1.15, opacity: 0.95, visible: true },
      lb:     { x: 25, y: 20, scale: 1.05, opacity: 0.95, visible: true },
      rb:     { x: 75, y: 20, scale: 1.05, opacity: 0.95, visible: true },
      rt:     { x: 88, y: 20, scale: 1.15, opacity: 0.95, visible: true },
      lstick: { x: 17, y: 66, scale: 1.05, opacity: 0.95, visible: true },
      dpad:   { x: 33, y: 80, scale: 0.85, opacity: 0.80, visible: true },
      abxy:   { x: 85, y: 58, scale: 1.0, opacity: 0.95, visible: true },
      rstick: { x: 66, y: 70, scale: 1.05, opacity: 0.95, visible: true },
      back:   { x: 44, y: 16, scale: 0.85, opacity: 0.75, visible: true },
      start:  { x: 56, y: 16, scale: 0.85, opacity: 0.75, visible: true },
      l3:     { x: 34, y: 44, scale: 0.85, opacity: 0.75, visible: false },
      r3:     { x: 66, y: 44, scale: 0.85, opacity: 0.75, visible: false },
    },
  };

  let editing = false;
  let currentPreset = 'default';
  let store = loadStore();
  let selectedId = null;
  let dragState = null;

  const editorBar = document.getElementById('editor-bar');
  const selectedNameEl = document.getElementById('editor-selected-name');
  const presetSelect = document.getElementById('preset-select');
  const scaleSlider = document.getElementById('editor-scale');
  const opacitySlider = document.getElementById('editor-opacity');
  const visibleCheck = document.getElementById('editor-visible');

  function clone(obj) {
    return JSON.parse(JSON.stringify(obj));
  }

  function loadStore() {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (raw) {
        const parsed = JSON.parse(raw);
        if (parsed && parsed.presets) {
          currentPreset = parsed.activePreset || 'default';
          return parsed;
        }
      }
    } catch { /* ignore */ }
    return { activePreset: 'default', presets: clone(PRESETS) };
  }

  function saveStore() {
    store.activePreset = currentPreset;
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(store));
    } catch { /* ignore */ }
  }

  function getLayout() {
    if (!store.presets[currentPreset]) {
      store.presets[currentPreset] = clone(PRESETS[currentPreset] || PRESETS.default);
    }
    return store.presets[currentPreset];
  }

  function applyControlElement(el, layout = getLayout()) {
    const id = el.dataset.control;
    const cfg = layout[id] || PRESETS.default[id];
    if (!cfg) return;
    el.style.left = `${cfg.x}%`;
    el.style.top = `${cfg.y}%`;
    el.style.setProperty('--scale', cfg.scale);
    el.style.setProperty('--opacity', cfg.opacity);
    el.classList.toggle('hidden-in-play', !cfg.visible);
  }

  function applyControlLayout(id) {
    const el = document.querySelector(`.gp-control[data-control="${id}"]`);
    if (el) applyControlElement(el);
  }

  function applyLayout() {
    const layout = getLayout();
    document.querySelectorAll('.gp-control').forEach((el) => applyControlElement(el, layout));
    presetSelect.value = currentPreset;
  }

  function selectControl(id) {
    selectedId = id;
    document.querySelectorAll('.gp-control').forEach((el) => {
      el.classList.toggle('selected', el.dataset.control === id);
    });
    const cfg = getLayout()[id];
    if (!cfg) return;
    selectedNameEl.textContent = window.P2GI18n.t('editorSelected', id.toUpperCase());
    scaleSlider.value = cfg.scale;
    opacitySlider.value = cfg.opacity;
    visibleCheck.checked = cfg.visible;
  }

  function setEditing(active) {
    editing = active;
    document.body.classList.toggle('editing', active);
    editorBar.classList.toggle('hidden', !active);
    document.getElementById('btn-edit-layout').classList.toggle('active', active);
    if (active) {
      selectControl(selectedId || 'lstick');
    } else {
      saveStore();
      document.querySelectorAll('.gp-control.selected').forEach((el) => el.classList.remove('selected'));
    }
  }

  function init() {
    applyLayout();

    document.getElementById('btn-edit-layout').addEventListener('click', () => setEditing(!editing));
    document.getElementById('btn-editor-done').addEventListener('click', () => setEditing(false));
    document.getElementById('btn-editor-reset').addEventListener('click', () => {
      store.presets[currentPreset] = clone(PRESETS[currentPreset] || PRESETS.default);
      applyLayout();
      if (selectedId) selectControl(selectedId);
      saveStore();
    });

    presetSelect.addEventListener('change', () => {
      currentPreset = presetSelect.value;
      applyLayout();
      if (selectedId) selectControl(selectedId);
      saveStore();
    });

    scaleSlider.addEventListener('input', () => {
      if (!selectedId) return;
      getLayout()[selectedId].scale = parseFloat(scaleSlider.value);
      applyLayout();
    });

    opacitySlider.addEventListener('input', () => {
      if (!selectedId) return;
      getLayout()[selectedId].opacity = parseFloat(opacitySlider.value);
      applyLayout();
    });

    visibleCheck.addEventListener('change', () => {
      if (!selectedId) return;
      getLayout()[selectedId].visible = visibleCheck.checked;
      applyLayout();
    });

    // Drag controls while in edit mode
    const stage = document.getElementById('gamepad-stage');
    stage.addEventListener('pointerdown', (e) => {
      if (!editing) return;
      const ctrl = e.target.closest('.gp-control');
      if (!ctrl) return;
      e.preventDefault();
      const id = ctrl.dataset.control;
      selectControl(id);
      const cfg = getLayout()[id];
      dragState = {
        pointerId: e.pointerId,
        id,
        startX: e.clientX,
        startY: e.clientY,
        origX: cfg.x,
        origY: cfg.y,
      };
      ctrl.setPointerCapture(e.pointerId);
    });

    stage.addEventListener('pointermove', (e) => {
      if (!editing || !dragState || e.pointerId !== dragState.pointerId) return;
      e.preventDefault();
      const dxPct = ((e.clientX - dragState.startX) / window.innerWidth) * 100;
      const dyPct = ((e.clientY - dragState.startY) / window.innerHeight) * 100;
      const cfg = getLayout()[dragState.id];
      cfg.x = Math.min(95, Math.max(5, Math.round((dragState.origX + dxPct) * 10) / 10));
      cfg.y = Math.min(92, Math.max(10, Math.round((dragState.origY + dyPct) * 10) / 10));
      applyLayout();
    });

    const endDrag = (e) => {
      if (dragState && e.pointerId === dragState.pointerId) {
        dragState = null;
        saveStore();
      }
    };
    stage.addEventListener('pointerup', endDrag);
    stage.addEventListener('pointercancel', endDrag);
  }

  return {
    init,
    isEditing: () => editing,
    applyLayout,
    applyControlLayout,
  };
})();
