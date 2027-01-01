(() => {
  'use strict';

  // ---------- DOM ----------
  const $ = (id) => document.getElementById(id);
  const els = {
    serverName: $('serverName'),
    modeBadge: $('modeBadge'),
    refreshBtn: $('refreshBtn'),
    breadcrumbs: $('breadcrumbs'),
    searchInput: $('searchInput'),
    newFolderBtn: $('newFolderBtn'),
    uploadBtn: $('uploadBtn'),
    fileInput: $('fileInput'),
    selectionBar: $('selectionBar'),
    selectionCount: $('selectionCount'),
    downloadSelectedBtn: $('downloadSelectedBtn'),
    deleteSelectedBtn: $('deleteSelectedBtn'),
    clearSelectionBtn: $('clearSelectionBtn'),
    fileTable: $('fileTable'),
    selectAll: $('selectAll'),
    fileList: $('fileList'),
    stateBox: $('stateBox'),
    stateIcon: $('stateIcon'),
    stateTitle: $('stateTitle'),
    stateText: $('stateText'),
    stateAction: $('stateAction'),
    dropOverlay: $('dropOverlay'),
    dropPath: $('dropPath'),
    queuePanel: $('queuePanel'),
    queueSummary: $('queueSummary'),
    overwriteToggle: $('overwriteToggle'),
    clearQueueBtn: $('clearQueueBtn'),
    toggleQueueBtn: $('toggleQueueBtn'),
    queueList: $('queueList'),
    modalBackdrop: $('modalBackdrop'),
    modalTitle: $('modalTitle'),
    modalText: $('modalText'),
    modalInput: $('modalInput'),
    modalError: $('modalError'),
    modalCancel: $('modalCancel'),
    modalConfirm: $('modalConfirm'),
    viewer: $('viewer'),
    viewerBack: $('viewerBack'),
    viewerClose: $('viewerClose'),
    viewerDownload: $('viewerDownload'),
    viewerName: $('viewerName'),
    viewerCounter: $('viewerCounter'),
    viewerStage: $('viewerStage'),
    viewerContent: $('viewerContent'),
    viewerPrev: $('viewerPrev'),
    viewerNext: $('viewerNext'),
    toastHost: $('toastHost')
  };

  // ---------- 常量 ----------
  const IMAGE_EXT = new Set(['jpg', 'jpeg', 'png', 'gif', 'webp', 'bmp', 'avif', 'ico']);
  const VIDEO_EXT = new Set(['mp4', 'webm', 'mov', 'm4v', 'ogv']);
  const AUDIO_EXT = new Set(['mp3', 'wav', 'ogg', 'oga', 'm4a', 'flac', 'aac']);
  const ARCHIVE_EXT = new Set(['zip', 'rar', '7z', 'tar', 'gz', 'bz2', 'xz', 'iso']);
  const DOC_EXT = new Set(['doc', 'docx', 'xls', 'xlsx', 'ppt', 'pptx', 'rtf', 'odt', 'ods', 'odp']);
  const CODE_EXT = new Set(['js', 'ts', 'jsx', 'tsx', 'css', 'html', 'htm', 'cs', 'cpp', 'c', 'h', 'py', 'java', 'go', 'rs', 'php', 'sh', 'bat', 'ps1', 'sql', 'json', 'xml', 'yaml', 'yml']);
  const TEXT_EXT = new Set(['txt', 'md', 'log', 'csv', 'json', 'xml', 'yaml', 'yml', 'ini', 'conf', 'js', 'ts', 'jsx', 'tsx', 'css', 'html', 'htm', 'cs', 'cpp', 'c', 'h', 'py', 'java', 'go', 'rs', 'php', 'sh', 'bat', 'ps1', 'sql']);

  const ICONS = {
    folder: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"/></svg>',
    file: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5"/></svg>',
    image: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4" width="18" height="16" rx="2"/><circle cx="8.5" cy="9.5" r="1.5"/><path d="m21 15-5-5L5 20"/></svg>',
    video: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="5" width="18" height="14" rx="2"/><path d="m10 9 5 3-5 3z"/></svg>',
    audio: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M9 18V6l10-2v12"/><circle cx="6.5" cy="18" r="2.5"/><circle cx="16.5" cy="16" r="2.5"/></svg>',
    archive: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M4 7h16v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2z"/><path d="M3 4h18v3H3z"/><path d="M10 11h4"/></svg>',
    pdf: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5"/><path d="M8.5 16.5c2-1 3.5-4 2.5-5s-2 3 1 4 3 1 3 1"/></svg>',
    doc: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5"/><path d="M9 13h6M9 17h6"/></svg>',
    code: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="m8 8-4 4 4 4"/><path d="m16 8 4 4-4 4"/><path d="m13.5 6-3 12"/></svg>',
    open: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M14 4h6v6"/><path d="M20 4 10 14"/><path d="M20 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1h5"/></svg>',
    download: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M12 4v12"/><path d="m7 11 5 5 5-5"/><path d="M4 20h16"/></svg>',
    preview: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12z"/><circle cx="12" cy="12" r="3"/></svg>',
    trash: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M4 7h16"/><path d="M9 7V5a1 1 0 0 1 1-1h4a1 1 0 0 1 1 1v2"/><path d="M6 7l1 12a2 2 0 0 0 2 2h6a2 2 0 0 0 2-2l1-12"/><path d="M10 11v6M14 11v6"/></svg>',
    close: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M6 6l12 12M18 6 6 18"/></svg>',
    emptyFolder: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"><path d="M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"/><path d="M9 13h6"/></svg>',
    warning: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3 2.5 20h19z"/><path d="M12 9v5"/><circle cx="12" cy="17" r=".6" fill="currentColor"/></svg>',
    spinner: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><path d="M21 12a9 9 0 1 1-6.2-8.56"/></svg>'
  };

  // ---------- 状态 ----------
  const state = {
    info: null,
    path: '',
    entries: [],
    selected: new Set(),
    filter: '',
    sortKey: 'name',
    sortDir: 'asc',
    loading: false,
    requestId: 0
  };

  const upload = {
    items: [],
    active: 0,
    maxConcurrent: 4,
    overwrite: false,
    collapsed: false,
    refreshTimer: 0,
    nextId: 1
  };

  const modal = { onConfirm: null, busy: false, confirmLabel: '确定', inputMode: false };

  // 页内媒体查看器：entries 为当前目录可预览项，index 为当前位置；pushed 表示已向 history 压入查看器状态
  const viewer = { open: false, pushed: false, entries: [], index: 0, entry: null, token: 0, touch: null };

  let dragDepth = 0;

  // ---------- 基础辅助 ----------
  function normalizePath(p) {
    return String(p || '').replace(/\\/g, '/').split('/').filter((s) => s.length > 0).join('/');
  }

  function joinPath(dir, name) {
    return dir ? `${dir}/${name}` : name;
  }

  function pathUrl(path) {
    return path ? `${location.pathname}?path=${encodeURIComponent(path)}` : location.pathname;
  }

  function readPathFromLocation() {
    const p = new URLSearchParams(location.search).get('path');
    return normalizePath(p || '');
  }

  function getExt(name) {
    const i = name.lastIndexOf('.');
    return i > 0 ? name.slice(i + 1).toLowerCase() : '';
  }

  function formatBytes(bytes) {
    const n = Number(bytes);
    if (!Number.isFinite(n) || n < 0) return '—';
    if (n < 1024) return `${Math.round(n)} B`;
    const units = ['KB', 'MB', 'GB', 'TB'];
    let value = n;
    let i = -1;
    do {
      value /= 1024;
      i++;
    } while (value >= 1024 && i < units.length - 1);
    const digits = value >= 100 ? 0 : value >= 10 ? 1 : 2;
    return `${value.toFixed(digits)} ${units[i]}`;
  }

  const dateFormatter = new Intl.DateTimeFormat('zh-CN', {
    year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hour12: false
  });

  function formatDate(iso) {
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return '—';
    return dateFormatter.format(d);
  }

  function formatFullDate(iso) {
    const d = new Date(iso);
    return Number.isNaN(d.getTime()) ? '' : d.toLocaleString('zh-CN', { hour12: false });
  }

  async function apiJson(url, options) {
    let res;
    try {
      res = await fetch(url, options);
    } catch (err) {
      throw new Error('网络连接失败，请确认共享服务仍在运行');
    }

    let data = null;
    const text = await res.text();
    if (text) {
      try { data = JSON.parse(text); } catch (err) { /* 非 JSON 响应 */ }
    }

    if (!res.ok) {
      const message = data && data.error ? data.error : `请求失败（HTTP ${res.status}）`;
      throw new Error(message);
    }

    return data || {};
  }

  function postJson(url, body) {
    return apiJson(url, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-LSS-Request': '1' },
      body: JSON.stringify(body)
    });
  }

  function toast(message, type = 'info', duration = 3200) {
    const el = document.createElement('div');
    el.className = `toast ${type}`;
    el.textContent = message;
    els.toastHost.appendChild(el);
    while (els.toastHost.children.length > 4) els.toastHost.firstElementChild.remove();
    setTimeout(() => {
      el.classList.add('out');
      setTimeout(() => el.remove(), 220);
    }, duration);
  }

  function canUpload() {
    return !!(state.info && state.info.allowWrite);
  }

  // ---------- 图标与分类 ----------
  function categoryFor(entry) {
    if (entry.isDirectory) return 'folder';
    const ext = getExt(entry.name);
    if (IMAGE_EXT.has(ext)) return 'image';
    if (VIDEO_EXT.has(ext)) return 'video';
    if (AUDIO_EXT.has(ext)) return 'audio';
    if (ARCHIVE_EXT.has(ext)) return 'archive';
    if (ext === 'pdf') return 'pdf';
    if (DOC_EXT.has(ext)) return 'doc';
    if (CODE_EXT.has(ext)) return 'code';
    return 'file';
  }

  function fileIconData(entry) {
    const category = categoryFor(entry);
    return {
      cls: category === 'file' ? '' : category,
      svg: ICONS[category] || ICONS.file
    };
  }

  function isPreviewable(name) {
    const ext = getExt(name);
    return IMAGE_EXT.has(ext) || VIDEO_EXT.has(ext) || AUDIO_EXT.has(ext) || TEXT_EXT.has(ext) || ext === 'pdf';
  }

  // ---------- 信息与导航 ----------
  function applyInfo() {
    const info = state.info || {};
    const name = info.name || 'LanShareSharp';
    const writable = !!info.allowWrite;

    els.serverName.textContent = name;
    document.title = `${name} · LanShareSharp`;
    els.modeBadge.textContent = writable ? '可读写共享' : '只读共享';
    els.modeBadge.className = 'badge ' + (writable ? 'badge-write' : 'badge-readonly');
    document.body.classList.toggle('readonly', !writable);

    if (!writable) {
      els.queuePanel.hidden = true;
      els.dropOverlay.hidden = true;
    }
  }

  async function init() {
    bindEvents();

    try {
      state.info = await apiJson('/api/info');
    } catch (err) {
      applyInfo();
      renderBreadcrumbs();
      showState('error', '无法连接到共享服务', err.message || '请确认 LanShareSharp 仍在运行，然后重试。', '重试', () => location.reload());
      return;
    }

    applyInfo();
    await navigate(readPathFromLocation(), false);
  }

  async function navigate(path, push = true) {
    if (viewer.open) closeViewerNow();
    const target = normalizePath(path);
    if (push) history.pushState({ path: target }, '', pathUrl(target));
    state.path = target;
    state.selected.clear();
    state.filter = '';
    els.searchInput.value = '';
    await loadDirectory();
  }

  async function loadDirectory() {
    const requestId = ++state.requestId;
    state.loading = true;
    els.fileTable.hidden = true;
    els.selectionBar.hidden = true;
    showState('loading', '正在加载…', '', null, null);

    try {
      const data = await apiJson(`/api/list?path=${encodeURIComponent(state.path)}`);
      if (requestId !== state.requestId) return;

      state.entries = Array.isArray(data.entries) ? data.entries : [];
      state.path = normalizePath(data.path || '');

      for (const name of Array.from(state.selected)) {
        if (!state.entries.some((e) => e.name === name)) state.selected.delete(name);
      }

      const expected = pathUrl(state.path);
      if (location.pathname + location.search !== expected) {
        history.replaceState({ path: state.path }, '', expected);
      }

      state.loading = false;
      renderBreadcrumbs();
      renderFiles();
      updateDropPath();
    } catch (err) {
      if (requestId !== state.requestId) return;
      state.loading = false;
      state.entries = [];
      renderBreadcrumbs();
      showState(
        'error',
        '无法打开此文件夹',
        err.message || '加载失败，请稍后重试。',
        state.path ? '返回根目录' : '重试',
        () => { if (state.path) navigate(''); else loadDirectory(); }
      );
    }
  }

  function renderBreadcrumbs() {
    els.breadcrumbs.replaceChildren();
    const segments = state.path ? state.path.split('/') : [];

    const root = document.createElement('button');
    root.type = 'button';
    root.className = 'crumb' + (segments.length === 0 ? ' current' : '');
    root.textContent = '根目录';
    root.title = '根目录';
    if (segments.length === 0) root.setAttribute('aria-current', 'page');
    else root.addEventListener('click', () => navigate(''));
    els.breadcrumbs.appendChild(root);

    let prefix = '';
    segments.forEach((segment, index) => {
      prefix = joinPath(prefix, segment);
      const current = index === segments.length - 1;

      const sep = document.createElement('span');
      sep.className = 'crumb-sep';
      sep.textContent = '›';
      sep.setAttribute('aria-hidden', 'true');
      els.breadcrumbs.appendChild(sep);

      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'crumb' + (current ? ' current' : '');
      btn.textContent = segment;
      btn.title = segment;
      if (current) {
        btn.setAttribute('aria-current', 'page');
      } else {
        const target = prefix;
        btn.addEventListener('click', () => navigate(target));
      }
      els.breadcrumbs.appendChild(btn);
    });
  }

  function updateDropPath() {
    els.dropPath.textContent = state.path ? `/${state.path}` : '根目录';
  }

  // ---------- 列表渲染 ----------
  function compareEntries(a, b) {
    if (a.isDirectory !== b.isDirectory) return a.isDirectory ? -1 : 1;

    let diff = 0;
    if (state.sortKey === 'size') {
      diff = (Number(a.size) || 0) - (Number(b.size) || 0);
    } else if (state.sortKey === 'modified') {
      diff = new Date(a.modifiedUtc).getTime() - new Date(b.modifiedUtc).getTime();
    } else {
      diff = a.name.localeCompare(b.name, 'zh-CN', { numeric: true, sensitivity: 'base' });
    }

    if (diff === 0) {
      diff = a.name.localeCompare(b.name, 'zh-CN', { numeric: true, sensitivity: 'base' });
    }
    return state.sortDir === 'asc' ? diff : -diff;
  }

  function getVisibleEntries() {
    const filter = state.filter.toLowerCase();
    return state.entries
      .filter((e) => !filter || e.name.toLowerCase().includes(filter))
      .sort(compareEntries);
  }

  function updateSortIndicators() {
    document.querySelectorAll('.sort-btn').forEach((btn) => {
      const active = btn.dataset.sort === state.sortKey;
      btn.classList.toggle('active', active);
      const indicator = btn.querySelector('.sort-ind');
      if (indicator) indicator.textContent = active ? (state.sortDir === 'asc' ? '▲' : '▼') : '↕';
      const th = btn.closest('th');
      if (th) th.setAttribute('aria-sort', active ? (state.sortDir === 'asc' ? 'ascending' : 'descending') : 'none');
    });
  }

  function renderFiles() {
    updateSortIndicators();
    const visible = getVisibleEntries();

    if (state.entries.length === 0) {
      els.fileTable.hidden = true;
      els.selectionBar.hidden = true;
      showState(
        'empty',
        '这里还没有文件',
        canUpload()
          ? '点击右上角的“上传文件”，或直接把多个文件拖到这里，即可开始传输。'
          : '当前共享为只读模式，暂时没有可浏览的文件。',
        null,
        null
      );
      return;
    }

    if (visible.length === 0) {
      els.fileTable.hidden = true;
      els.selectionBar.hidden = true;
      showState(
        'empty',
        '没有匹配的项目',
        `当前文件夹中没有名称包含“${state.filter}”的文件或文件夹。`,
        '清除筛选',
        () => {
          els.searchInput.value = '';
          state.filter = '';
          state.selected.clear();
          renderFiles();
        }
      );
      return;
    }

    els.stateBox.hidden = true;
    els.fileTable.hidden = false;

    const fragment = document.createDocumentFragment();
    for (const entry of visible) fragment.appendChild(buildRow(entry));
    els.fileList.replaceChildren(fragment);
    updateSelectionUi(visible);
  }

  function buildRow(entry) {
    const tr = document.createElement('tr');
    tr.dataset.name = entry.name;
    const selected = state.selected.has(entry.name);
    if (selected) tr.classList.add('selected');

    // 复选框
    const tdCheck = document.createElement('td');
    tdCheck.className = 'col-check';
    const checkbox = document.createElement('input');
    checkbox.type = 'checkbox';
    checkbox.className = 'row-check';
    checkbox.checked = selected;
    checkbox.setAttribute('aria-label', `选择 ${entry.name}`);
    checkbox.addEventListener('change', () => toggleSelect(entry.name, checkbox.checked));
    tdCheck.appendChild(checkbox);
    tr.appendChild(tdCheck);

    // 名称
    const tdName = document.createElement('td');
    const nameCell = document.createElement('div');
    nameCell.className = 'name-cell';

    const iconData = fileIconData(entry);
    const icon = document.createElement('span');
    icon.className = 'file-icon' + (iconData.cls ? ' ' + iconData.cls : '');
    icon.innerHTML = iconData.svg;
    icon.setAttribute('aria-hidden', 'true');

    const nameBtn = document.createElement('button');
    nameBtn.type = 'button';
    nameBtn.className = 'file-name' + (entry.isDirectory ? ' is-folder' : '');
    nameBtn.textContent = entry.name;
    if (entry.isDirectory) {
      nameBtn.title = `打开文件夹 ${entry.name}`;
      nameBtn.addEventListener('click', () => navigate(joinPath(state.path, entry.name)));
    } else if (isPreviewable(entry.name)) {
      nameBtn.title = `预览 ${entry.name}`;
      nameBtn.addEventListener('click', () => openViewer(entry.name));
    } else {
      nameBtn.title = `下载 ${entry.name}`;
      nameBtn.addEventListener('click', () => triggerDownload(joinPath(state.path, entry.name)));
    }

    nameCell.append(icon, nameBtn);
    tdName.appendChild(nameCell);
    tr.appendChild(tdName);

    // 大小
    const tdSize = document.createElement('td');
    tdSize.className = 'col-size';
    tdSize.textContent = entry.isDirectory ? '—' : formatBytes(entry.size);
    tr.appendChild(tdSize);

    // 修改时间
    const tdModified = document.createElement('td');
    tdModified.className = 'col-modified';
    tdModified.textContent = formatDate(entry.modifiedUtc);
    tdModified.title = formatFullDate(entry.modifiedUtc);
    tr.appendChild(tdModified);

    // 操作
    const tdActions = document.createElement('td');
    tdActions.className = 'col-actions';
    const actions = document.createElement('div');
    actions.className = 'row-actions';
    const fullPath = joinPath(state.path, entry.name);

    if (entry.isDirectory) {
      actions.appendChild(makeAction('open', '打开', ICONS.open, `打开文件夹 ${entry.name}`, 'act-primary', () => navigate(fullPath)));
      actions.appendChild(makeAction('download', '下载', ICONS.download, `打包下载 ${entry.name}.zip`, '', () => triggerDownload(fullPath)));
    } else {
      actions.appendChild(makeAction('download', '下载', ICONS.download, `下载 ${entry.name}`, 'act-primary', () => triggerDownload(fullPath)));
      if (isPreviewable(entry.name)) {
        actions.appendChild(makeAction('preview', '预览', ICONS.preview, `预览 ${entry.name}`, '', () => openViewer(entry.name)));
      }
    }

    if (canUpload()) {
      actions.appendChild(makeAction('delete', '删除', ICONS.trash, `删除 ${entry.name}`, 'act-danger', () => confirmDelete([entry.name])));
    }

    tdActions.appendChild(actions);
    tr.appendChild(tdActions);
    return tr;
  }

  function makeAction(key, label, iconSvg, title, extraClass, handler) {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'act' + (extraClass ? ' ' + extraClass : '');
    btn.dataset.action = key;
    btn.title = title;
    btn.setAttribute('aria-label', title);
    btn.innerHTML = iconSvg;
    const span = document.createElement('span');
    span.className = 'label';
    span.textContent = label;
    btn.appendChild(span);
    btn.addEventListener('click', handler);
    return btn;
  }

  function showState(kind, title, text, actionLabel, onAction) {
    els.stateBox.hidden = false;
    els.stateIcon.className = 'state-icon' + (kind === 'error' ? ' error' : kind === 'loading' ? ' loading' : '');
    els.stateIcon.innerHTML = kind === 'loading' ? ICONS.spinner : kind === 'error' ? ICONS.warning : ICONS.emptyFolder;
    els.stateTitle.textContent = title || '';
    els.stateText.textContent = text || '';
    els.stateText.hidden = !text;

    if (actionLabel && typeof onAction === 'function') {
      els.stateAction.hidden = false;
      els.stateAction.textContent = actionLabel;
      els.stateAction.onclick = onAction;
    } else {
      els.stateAction.hidden = true;
      els.stateAction.onclick = null;
    }
  }

  // ---------- 选择 ----------
  function toggleSelect(name, checked) {
    if (checked) state.selected.add(name);
    else state.selected.delete(name);

    const row = Array.from(els.fileList.children).find((tr) => tr.dataset.name === name);
    if (row) {
      row.classList.toggle('selected', checked);
      const cb = row.querySelector('.row-check');
      if (cb) cb.checked = checked;
    }
    updateSelectionUi();
  }

  function updateSelectionUi(visibleEntries) {
    const visible = visibleEntries || getVisibleEntries();
    const count = state.selected.size;

    els.selectionBar.hidden = count === 0;
    els.selectionCount.textContent = `已选 ${count} 项`;
    els.deleteSelectedBtn.hidden = !canUpload();

    const visibleSelected = visible.filter((e) => state.selected.has(e.name)).length;
    els.selectAll.checked = visible.length > 0 && visibleSelected === visible.length;
    els.selectAll.indeterminate = visibleSelected > 0 && visibleSelected < visible.length;
  }

  // ---------- 下载与预览 ----------
  function triggerDownload(fullPath) {
    const a = document.createElement('a');
    a.href = `/api/download?path=${encodeURIComponent(fullPath)}`;
    a.download = '';
    a.style.display = 'none';
    document.body.appendChild(a);
    a.click();
    setTimeout(() => a.remove(), 1000);
  }

  // ---------- 页内媒体查看器（图片 / 视频 / 音频 / PDF / 文本） ----------

  function openViewer(name, fromHistory) {
    const list = getVisibleEntries().filter((e) => !e.isDirectory && isPreviewable(e.name));
    let index = list.findIndex((e) => e.name === name);

    if (index < 0) {
      const entry = state.entries.find((e) => e.name === name);
      if (!entry || entry.isDirectory || !isPreviewable(entry.name)) return;
      list.push(entry);
      index = list.length - 1;
    }

    viewer.entries = list;
    viewer.index = index;
    viewer.open = true;
    viewer.token++;
    els.viewer.hidden = false;
    document.body.classList.add('viewer-open');
    renderViewerItem();

    // 压入一条相同的 URL 历史记录：手机系统返回键 / Edge 返回手势会触发 popstate，
    // 我们拦截它并关闭查看器，而不是离开当前目录或回到空白页。
    if (!fromHistory && !viewer.pushed) {
      history.pushState({ path: state.path, viewer: true, name }, '', location.href);
      viewer.pushed = true;
    }
  }

  function requestCloseViewer() {
    if (!viewer.open) return;
    if (viewer.pushed) {
      history.back(); // 由 popstate 统一收尾，避免残留查看器历史记录
    } else {
      closeViewerNow();
    }
  }

  function closeViewerNow() {
    if (!viewer.open) return;
    viewer.open = false;
    viewer.pushed = false;
    viewer.token++;
    viewer.entry = null;
    viewer.entries = [];
    viewer.index = 0;

    const media = els.viewerContent.querySelector('video, audio');
    if (media) {
      try {
        media.pause();
        media.removeAttribute('src');
        media.load();
      } catch (err) { /* 忽略释放媒体时的异常 */ }
    }

    els.viewerContent.replaceChildren();
    els.viewer.hidden = true;
    document.body.classList.remove('viewer-open');
    els.viewerName.textContent = '';
    els.viewerName.title = '';
    els.viewerCounter.textContent = '';
  }

  function stepViewer(delta) {
    if (!viewer.open || viewer.entries.length <= 1) return;
    const count = viewer.entries.length;
    viewer.index = (viewer.index + delta + count) % count;
    viewer.token++;
    renderViewerItem();
  }

  function renderViewerItem() {
    const item = viewer.entries[viewer.index];
    if (!item) return;

    viewer.entry = item;
    const token = ++viewer.token;
    const hasMultiple = viewer.entries.length > 1;

    els.viewerName.textContent = item.name;
    els.viewerName.title = item.name;
    els.viewerCounter.textContent = hasMultiple ? `${viewer.index + 1} / ${viewer.entries.length}` : '';
    els.viewerPrev.hidden = !hasMultiple;
    els.viewerNext.hidden = !hasMultiple;

    const oldMedia = els.viewerContent.querySelector('video, audio');
    if (oldMedia) {
      try {
        oldMedia.pause();
        oldMedia.removeAttribute('src');
        oldMedia.load();
      } catch (err) { /* 忽略 */ }
    }
    els.viewerContent.replaceChildren();

    const url = `/api/view?path=${encodeURIComponent(joinPath(state.path, item.name))}`;
    const ext = getExt(item.name);

    if (IMAGE_EXT.has(ext)) {
      const img = document.createElement('img');
      img.className = 'viewer-media viewer-image';
      img.alt = item.name;
      img.draggable = false;
      img.decoding = 'async';
      img.addEventListener('error', () => {
        if (token !== viewer.token) return;
        els.viewerContent.replaceChildren(createViewerMessage('图片加载失败，可能文件已被移动或格式不受支持。'));
      });
      img.src = url;
      els.viewerContent.appendChild(img);
      return;
    }

    if (VIDEO_EXT.has(ext)) {
      const video = document.createElement('video');
      video.className = 'viewer-media viewer-video';
      video.controls = true;
      video.playsInline = true;
      video.setAttribute('playsinline', '');
      video.setAttribute('webkit-playsinline', '');
      video.preload = 'metadata';
      video.src = url;
      video.addEventListener('error', () => {
        if (token !== viewer.token) return;
        els.viewerContent.replaceChildren(createViewerMessage('视频无法播放，可能是编码不受浏览器支持，请点击右上角下载后使用本地播放器打开。'));
      });
      els.viewerContent.appendChild(video);
      const playPromise = video.play();
      if (playPromise && typeof playPromise.catch === 'function') playPromise.catch(() => { /* 移动端自动播放被拦截时由用户点击播放 */ });
      return;
    }

    if (AUDIO_EXT.has(ext)) {
      const audio = document.createElement('audio');
      audio.className = 'viewer-media viewer-audio';
      audio.controls = true;
      audio.preload = 'metadata';
      audio.src = url;
      audio.addEventListener('error', () => {
        if (token !== viewer.token) return;
        els.viewerContent.replaceChildren(createViewerMessage('音频无法播放，请下载后使用本地播放器打开。'));
      });
      els.viewerContent.appendChild(audio);
      const playPromise = audio.play();
      if (playPromise && typeof playPromise.catch === 'function') playPromise.catch(() => {});
      return;
    }

    if (ext === 'pdf') {
      const frame = document.createElement('iframe');
      frame.className = 'viewer-frame';
      frame.src = url;
      frame.title = item.name;
      els.viewerContent.appendChild(frame);
      return;
    }

    if (TEXT_EXT.has(ext)) {
      const pre = document.createElement('pre');
      pre.className = 'viewer-text';
      pre.textContent = '正在读取…';
      els.viewerContent.appendChild(pre);

      fetch(url, { cache: 'no-store' })
        .then((res) => {
          if (!res.ok) throw new Error(`读取失败（HTTP ${res.status}）`);
          return res.text();
        })
        .then((text) => {
          if (token !== viewer.token) return;
          pre.textContent = text.length > 0 ? text : '（空文件）';
        })
        .catch((err) => {
          if (token !== viewer.token) return;
          pre.textContent = `无法读取文本：${err && err.message ? err.message : '网络错误'}`;
        });
      return;
    }

    els.viewerContent.appendChild(createViewerMessage('该文件类型暂不支持页内预览，请点击右上角下载。'));
  }

  function createViewerMessage(text) {
    const div = document.createElement('div');
    div.className = 'viewer-message';
    div.textContent = text;
    return div;
  }

  function downloadSelected() {
    const names = Array.from(state.selected);
    if (names.length === 0) return;

    if (names.length === 1) {
      const entry = state.entries.find((e) => e.name === names[0]);
      if (entry) {
        triggerDownload(joinPath(state.path, entry.name));
        return;
      }
    }

    submitZipForm(names);
  }

  function submitZipForm(names) {
    const form = document.createElement('form');
    form.method = 'POST';
    form.action = '/api/zip';
    form.target = 'lss-zip-frame';
    form.hidden = true;

    const addField = (fieldName, value) => {
      const input = document.createElement('input');
      input.type = 'hidden';
      input.name = fieldName;
      input.value = value;
      form.appendChild(input);
    };

    addField('dir', state.path);
    names.forEach((name) => addField('name', name));

    document.body.appendChild(form);
    form.submit();
    setTimeout(() => form.remove(), 1500);
    toast(`正在打包下载 ${names.length} 项，请稍候…`, 'info');
  }

  // ---------- 弹窗 ----------
  function openModal(options) {
    modal.onConfirm = options.onConfirm || null;
    modal.busy = false;
    modal.confirmLabel = options.confirmLabel || '确定';
    modal.inputMode = !!options.input;

    els.modalTitle.textContent = options.title || '';
    els.modalText.textContent = options.text || '';
    els.modalText.hidden = !options.text;
    els.modalInput.hidden = !options.input;
    els.modalInput.value = options.value || '';
    els.modalInput.placeholder = options.placeholder || '';
    els.modalInput.disabled = false;
    els.modalError.hidden = true;
    els.modalError.textContent = '';
    els.modalConfirm.textContent = modal.confirmLabel;
    els.modalConfirm.className = 'btn ' + (options.danger ? 'btn-danger-solid' : 'btn-primary');
    els.modalConfirm.disabled = false;
    els.modalCancel.disabled = false;
    els.modalBackdrop.hidden = false;

    requestAnimationFrame(() => {
      if (options.input) {
        els.modalInput.focus();
        els.modalInput.select();
      } else {
        els.modalConfirm.focus();
      }
    });
  }

  function closeModal() {
    if (modal.busy) return;
    els.modalBackdrop.hidden = true;
    modal.onConfirm = null;
  }

  function setModalBusy(busy) {
    els.modalCancel.disabled = busy;
    els.modalConfirm.disabled = busy;
    els.modalInput.disabled = busy;
    els.modalConfirm.textContent = busy ? '处理中…' : modal.confirmLabel;
    if (busy) {
      els.modalError.hidden = true;
      els.modalError.textContent = '';
    }
  }

  async function submitModal() {
    if (modal.busy || !modal.onConfirm) return;

    modal.busy = true;
    setModalBusy(true);

    try {
      const keepOpen = await modal.onConfirm(els.modalInput.value);
      modal.busy = false;
      if (keepOpen === true) {
        setModalBusy(false);
      } else {
        els.modalBackdrop.hidden = true;
        modal.onConfirm = null;
      }
    } catch (err) {
      modal.busy = false;
      setModalBusy(false);
      els.modalError.textContent = (err && err.message) || '操作失败，请重试';
      els.modalError.hidden = false;
      if (modal.inputMode) els.modalInput.focus();
    }
  }

  function openNewFolderModal() {
    if (!canUpload()) return;

    openModal({
      title: '新建文件夹',
      text: `将在${state.path ? `“/${state.path}”` : '根目录'}中创建一个新文件夹。`,
      input: true,
      placeholder: '文件夹名称',
      confirmLabel: '创建',
      onConfirm: async (value) => {
        const name = String(value || '').trim();
        if (!name) throw new Error('请输入文件夹名称');
        if (name === '.' || name === '..' || /[\\/:*?"<>|]/.test(name) || /[. ]$/.test(name)) {
          throw new Error('名称不能包含 \\ / : * ? " < > |，且不能以句点或空格结尾');
        }

        const res = await postJson('/api/mkdir', { path: state.path, name });
        toast(`已新建文件夹“${res.name || name}”`, 'success');
        await loadDirectory();
        return false;
      }
    });
  }

  function confirmDelete(names) {
    if (!canUpload() || !names || names.length === 0) return;

    const single = names.length === 1;
    const entry = single ? state.entries.find((e) => e.name === names[0]) : null;
    let message;
    if (single) {
      message = entry && entry.isDirectory
        ? `确定要删除文件夹“${names[0]}”吗？文件夹内的所有内容也会被一并删除，此操作无法撤销。`
        : `确定要删除“${names[0]}”吗？此操作无法撤销。`;
    } else {
      message = `确定要删除所选的 ${names.length} 项吗？所选文件夹内的所有内容也会被一并删除，此操作无法撤销。`;
    }

    openModal({
      title: '删除确认',
      text: message,
      confirmLabel: '删除',
      danger: true,
      onConfirm: async () => {
        const res = await postJson('/api/delete', { dir: state.path, names });
        const errors = Array.isArray(res.errors) ? res.errors : [];
        const deleted = Number(res.deleted) || 0;

        if (errors.length > 0) {
          toast(`已删除 ${deleted} 项，${errors.length} 项失败：${errors[0]}`, 'error', 5200);
        } else {
          toast(`已删除 ${deleted} 项`, 'success');
        }

        names.forEach((name) => state.selected.delete(name));
        await loadDirectory();
        return false;
      }
    });
  }

  // ---------- 上传队列 ----------
  function enqueueFiles(fileList) {
    if (!canUpload()) {
      toast('当前为只读共享，无法上传文件', 'error');
      return;
    }

    const files = Array.from(fileList || []);
    if (files.length === 0) return;

    const targetDir = state.path;
    for (const file of files) {
      upload.items.push({
        id: upload.nextId++,
        file,
        name: file.name || '未命名文件',
        size: Number(file.size) || 0,
        loaded: 0,
        status: 'queued',
        error: '',
        finalName: '',
        xhr: null,
        speed: 0,
        lastTs: 0,
        lastLoaded: 0,
        dir: targetDir,
        refs: null
      });
    }

    upload.collapsed = false;
    els.queuePanel.hidden = false;
    els.queuePanel.classList.remove('collapsed');
    updateToggleQueueButton();
    renderQueue();
    pumpUploads();
  }

  function pumpUploads() {
    while (upload.active < upload.maxConcurrent) {
      const next = upload.items.find((item) => item.status === 'queued');
      if (!next) break;
      startUpload(next);
    }
    updateQueueHeader();
  }

  function startUpload(item) {
    item.status = 'uploading';
    upload.active++;
    item.loaded = 0;
    item.speed = 0;
    item.lastTs = performance.now();
    item.lastLoaded = 0;

    const xhr = new XMLHttpRequest();
    item.xhr = xhr;

    const overwrite = upload.overwrite ? 'true' : 'false';
    const url = `/api/upload?dir=${encodeURIComponent(item.dir)}&name=${encodeURIComponent(item.name)}&overwrite=${overwrite}`;

    xhr.open('POST', url, true);
    xhr.setRequestHeader('Content-Type', 'application/octet-stream');
    xhr.setRequestHeader('X-LSS-Request', '1');

    xhr.upload.onprogress = (event) => {
      if (item.status !== 'uploading' || item.xhr !== xhr) return;

      const now = performance.now();
      const loaded = Math.min(event.loaded, item.size || event.loaded);
      item.loaded = loaded;

      const elapsed = (now - item.lastTs) / 1000;
      if (elapsed >= 0.2) {
        const instant = Math.max(0, (event.loaded - item.lastLoaded) / elapsed);
        item.speed = item.speed > 0 ? item.speed * 0.65 + instant * 0.35 : instant;
        item.lastTs = now;
        item.lastLoaded = event.loaded;
      }

      updateQueueItem(item);
    };

    xhr.onload = () => {
      if (item.status !== 'uploading' || item.xhr !== xhr) return;

      if (xhr.status >= 200 && xhr.status < 300) {
        try {
          const data = JSON.parse(xhr.responseText || '{}');
          if (data && data.name) item.finalName = data.name;
        } catch (err) { /* 忽略解析失败 */ }
        item.loaded = item.size;
        settleUpload(item, 'done', '');
        scheduleRefreshAfterUpload();
      } else {
        settleUpload(item, 'error', parseXhrError(xhr));
      }
    };

    xhr.onerror = () => {
      if (item.status === 'uploading' && item.xhr === xhr) settleUpload(item, 'error', '网络连接中断，上传失败');
    };

    xhr.onabort = () => {
      if (item.status === 'uploading' && item.xhr === xhr) settleUpload(item, 'canceled', '');
    };

    updateQueueItem(item);

    try {
      xhr.send(item.file);
    } catch (err) {
      settleUpload(item, 'error', '无法发送文件');
    }
  }

  function settleUpload(item, status, error) {
    if (item.status !== 'uploading') return;

    const xhr = item.xhr;
    item.xhr = null;
    item.status = status;
    item.error = error || '';
    item.speed = 0;

    if (status === 'canceled' && xhr) {
      try { xhr.abort(); } catch (err) { /* 忽略 */ }
    }

    upload.active = Math.max(0, upload.active - 1);
    updateQueueItem(item);
    pumpUploads();
  }

  function cancelUpload(item) {
    if (item.status === 'queued') {
      item.status = 'canceled';
      updateQueueItem(item);
      updateQueueHeader();
    } else if (item.status === 'uploading') {
      settleUpload(item, 'canceled', '');
    }
  }

  function parseXhrError(xhr) {
    try {
      const data = JSON.parse(xhr.responseText || '{}');
      if (data && data.error) return data.error;
    } catch (err) { /* 忽略 */ }

    if (xhr.status === 0) return '网络连接中断';
    return `上传失败（HTTP ${xhr.status}）`;
  }

  function queueStatusText(item) {
    switch (item.status) {
      case 'queued':
        return `${formatBytes(item.size)} · 等待中`;
      case 'uploading': {
        if (item.size === 0) return '上传中…';
        const speed = item.speed > 0 ? ` · ${formatBytes(item.speed)}/s` : '';
        return `${formatBytes(item.loaded)} / ${formatBytes(item.size)}${speed}`;
      }
      case 'done':
        if (item.finalName && item.finalName !== item.name) return `完成 · 另存为 ${item.finalName}`;
        return `完成 · ${formatBytes(item.size)}`;
      case 'error':
        return `失败：${item.error || '上传失败'}`;
      case 'canceled':
        return '已取消';
      default:
        return '';
    }
  }

  function updateQueueItem(item) {
    const refs = item.refs;
    if (!refs || !refs.row.isConnected) {
      renderQueue();
      return;
    }

    const total = item.size || 0;
    const percent = total > 0
      ? Math.max(0, Math.min(100, (item.loaded / total) * 100))
      : (item.status === 'done' ? 100 : 0);

    refs.row.dataset.status = item.status;
    refs.fill.style.width = `${percent}%`;

    let statusClass = 'q-status';
    if (item.status === 'done') statusClass += ' done';
    else if (item.status === 'error') statusClass += ' error';
    refs.status.className = statusClass;
    refs.status.textContent = queueStatusText(item);
    refs.status.title = refs.status.textContent;

    refs.cancel.hidden = !(item.status === 'queued' || item.status === 'uploading');
  }

  function renderQueue() {
    if (upload.items.length === 0) {
      els.queuePanel.hidden = true;
      els.queueList.replaceChildren();
      return;
    }

    const fragment = document.createDocumentFragment();
    for (const item of upload.items) {
      const row = document.createElement('div');
      row.className = 'q-item';

      const iconData = fileIconData({ name: item.name, isDirectory: false });
      const icon = document.createElement('span');
      icon.className = 'file-icon' + (iconData.cls ? ' ' + iconData.cls : '');
      icon.innerHTML = iconData.svg;
      icon.setAttribute('aria-hidden', 'true');

      const main = document.createElement('div');
      main.className = 'q-main';
      const top = document.createElement('div');
      top.className = 'q-top';
      const name = document.createElement('span');
      name.className = 'q-name';
      name.textContent = item.name;
      name.title = item.name;
      const status = document.createElement('span');
      status.className = 'q-status';
      top.append(name, status);

      const bar = document.createElement('div');
      bar.className = 'q-bar';
      const fill = document.createElement('div');
      fill.className = 'q-fill';
      bar.appendChild(fill);
      main.append(top, bar);

      const cancel = document.createElement('button');
      cancel.type = 'button';
      cancel.className = 'icon-btn q-cancel';
      cancel.title = '取消上传';
      cancel.setAttribute('aria-label', `取消上传 ${item.name}`);
      cancel.innerHTML = ICONS.close;
      cancel.addEventListener('click', () => cancelUpload(item));

      row.append(icon, main, cancel);
      item.refs = { row, fill, status, cancel };
      fragment.appendChild(row);
    }

    els.queueList.replaceChildren(fragment);
    for (const item of upload.items) updateQueueItem(item);
    updateQueueHeader();
  }

  function updateQueueHeader() {
    const total = upload.items.length;
    if (total === 0) {
      els.queuePanel.hidden = true;
      return;
    }

    els.queuePanel.hidden = false;

    let done = 0;
    let failed = 0;
    let canceled = 0;
    let active = 0;
    let queued = 0;

    for (const item of upload.items) {
      if (item.status === 'done') done++;
      else if (item.status === 'error') failed++;
      else if (item.status === 'canceled') canceled++;
      else if (item.status === 'uploading') active++;
      else if (item.status === 'queued') queued++;
    }

    const finished = done + failed + canceled;
    let summary = `${done}/${total} 已完成`;
    if (active > 0) summary += ` · ${active} 个上传中`;
    else if (queued > 0) summary += ` · ${queued} 个等待中`;
    if (failed > 0) summary += ` · ${failed} 个失败`;
    if (canceled > 0) summary += ` · ${canceled} 个已取消`;
    els.queueSummary.textContent = summary;

    els.clearQueueBtn.disabled = finished === 0;

    const dot = els.queuePanel.querySelector('.queue-dot');
    if (dot) dot.classList.toggle('idle', active === 0 && queued === 0);

    // 全部成功完成后自动折叠为标题栏，避免遮挡文件列表；有失败项时保持展开提醒用户
    if (finished === total && total > 0 && failed === 0 && !upload.collapsed) {
      upload.collapsed = true;
      els.queuePanel.classList.add('collapsed');
      updateToggleQueueButton();
    }
  }

  function clearFinishedUploads() {
    upload.items = upload.items.filter((item) => item.status === 'queued' || item.status === 'uploading');
    renderQueue();
    updateQueueHeader();
  }

  function toggleQueue() {
    upload.collapsed = !upload.collapsed;
    els.queuePanel.classList.toggle('collapsed', upload.collapsed);
    updateToggleQueueButton();
  }

  function updateToggleQueueButton() {
    const label = upload.collapsed ? '展开传输队列' : '折叠传输队列';
    els.toggleQueueBtn.title = label;
    els.toggleQueueBtn.setAttribute('aria-label', label);
  }

  function scheduleRefreshAfterUpload() {
    clearTimeout(upload.refreshTimer);
    upload.refreshTimer = setTimeout(() => {
      if (upload.active === 0) loadDirectory();
    }, 500);
  }

  // ---------- 拖拽上传 ----------
  function hasFileDrag(event) {
    return !!(event.dataTransfer && Array.from(event.dataTransfer.types || []).includes('Files'));
  }

  function bindDragAndDrop() {
    window.addEventListener('dragenter', (event) => {
      if (!hasFileDrag(event)) return;
      event.preventDefault();
      if (!canUpload()) return;
      dragDepth++;
      els.dropOverlay.hidden = false;
      updateDropPath();
    });

    window.addEventListener('dragover', (event) => {
      if (!hasFileDrag(event)) return;
      event.preventDefault();
      if (canUpload() && event.dataTransfer) event.dataTransfer.dropEffect = 'copy';
    });

    window.addEventListener('dragleave', (event) => {
      if (!hasFileDrag(event) || !canUpload()) return;
      dragDepth = Math.max(0, dragDepth - 1);
      if (dragDepth === 0) els.dropOverlay.hidden = true;
    });

    window.addEventListener('drop', (event) => {
      if (!hasFileDrag(event)) return;
      event.preventDefault();
      dragDepth = 0;
      els.dropOverlay.hidden = true;

      if (!canUpload()) {
        toast('当前为只读共享，无法上传文件', 'error');
        return;
      }

      if (event.dataTransfer && event.dataTransfer.files && event.dataTransfer.files.length > 0) {
        enqueueFiles(event.dataTransfer.files);
      }
    });
  }

  // ---------- 键盘 ----------
  function onDocumentKeyDown(event) {
    // 查看器打开时优先处理：Esc 关闭、方向键切换；其它快捷键不生效
    if (viewer.open) {
      if (event.key === 'Escape') {
        event.preventDefault();
        requestCloseViewer();
        return;
      }
      if (event.key === 'ArrowLeft') {
        event.preventDefault();
        stepViewer(-1);
        return;
      }
      if (event.key === 'ArrowRight') {
        event.preventDefault();
        stepViewer(1);
        return;
      }
      return;
    }

    if (event.key === 'Escape') {
      if (!els.modalBackdrop.hidden) {
        event.preventDefault();
        closeModal();
        return;
      }
      if (!els.dropOverlay.hidden) {
        dragDepth = 0;
        els.dropOverlay.hidden = true;
        return;
      }
      if (document.activeElement === els.searchInput && els.searchInput.value) {
        els.searchInput.value = '';
        els.searchInput.dispatchEvent(new Event('input'));
      }
      return;
    }

    if (event.key === '/' && els.modalBackdrop.hidden) {
      const tag = (document.activeElement && document.activeElement.tagName) || '';
      if (tag !== 'INPUT' && tag !== 'TEXTAREA') {
        event.preventDefault();
        els.searchInput.focus();
        els.searchInput.select();
      }
    }
  }

  // ---------- 事件绑定 ----------
  function bindEvents() {
    els.refreshBtn.addEventListener('click', () => loadDirectory());

    els.uploadBtn.addEventListener('click', () => els.fileInput.click());
    els.fileInput.addEventListener('change', () => {
      const files = Array.from(els.fileInput.files || []);
      els.fileInput.value = '';
      if (files.length > 0) enqueueFiles(files);
    });

    els.newFolderBtn.addEventListener('click', openNewFolderModal);

    els.searchInput.addEventListener('input', () => {
      state.filter = els.searchInput.value.trim();
      if (state.selected.size > 0) state.selected.clear();
      renderFiles();
    });

    els.selectAll.addEventListener('change', () => {
      const visible = getVisibleEntries();
      if (els.selectAll.checked) visible.forEach((e) => state.selected.add(e.name));
      else state.selected.clear();
      renderFiles();
    });

    els.downloadSelectedBtn.addEventListener('click', downloadSelected);
    els.deleteSelectedBtn.addEventListener('click', () => confirmDelete(Array.from(state.selected)));
    els.clearSelectionBtn.addEventListener('click', () => {
      state.selected.clear();
      renderFiles();
    });

    document.querySelectorAll('.sort-btn').forEach((btn) => {
      btn.addEventListener('click', () => {
        const key = btn.dataset.sort;
        if (state.sortKey === key) {
          state.sortDir = state.sortDir === 'asc' ? 'desc' : 'asc';
        } else {
          state.sortKey = key;
          state.sortDir = key === 'modified' ? 'desc' : 'asc';
        }
        renderFiles();
      });
    });

    els.overwriteToggle.addEventListener('change', () => {
      upload.overwrite = els.overwriteToggle.checked;
    });

    els.clearQueueBtn.addEventListener('click', clearFinishedUploads);
    els.toggleQueueBtn.addEventListener('click', toggleQueue);

    els.modalConfirm.addEventListener('click', submitModal);
    els.modalCancel.addEventListener('click', closeModal);
    els.modalInput.addEventListener('input', () => {
      els.modalError.hidden = true;
    });
    els.modalInput.addEventListener('keydown', (event) => {
      if (event.key === 'Enter') {
        event.preventDefault();
        submitModal();
      }
    });
    els.modalBackdrop.addEventListener('mousedown', (event) => {
      if (event.target === els.modalBackdrop) closeModal();
    });

    // 查看器按钮：返回/关闭都走 history.back()，让 popstate 统一清理，避免历史记录残留
    els.viewerBack.addEventListener('click', requestCloseViewer);
    els.viewerClose.addEventListener('click', requestCloseViewer);
    els.viewerPrev.addEventListener('click', () => stepViewer(-1));
    els.viewerNext.addEventListener('click', () => stepViewer(1));
    els.viewerDownload.addEventListener('click', () => {
      if (viewer.entry) triggerDownload(joinPath(state.path, viewer.entry.name));
    });

    // 触摸左右滑动切换（图片 / 文本等；视频、音频、PDF 交给原生控件，避免与进度条冲突）
    els.viewerStage.addEventListener('touchstart', (event) => {
      if (!viewer.open || event.touches.length !== 1) {
        viewer.touch = null;
        return;
      }
      const target = event.target;
      const tag = target && target.tagName ? target.tagName : '';
      if (tag === 'VIDEO' || tag === 'AUDIO' || tag === 'IFRAME' || tag === 'INPUT') {
        viewer.touch = null;
        return;
      }
      viewer.touch = { x: event.touches[0].clientX, y: event.touches[0].clientY, time: Date.now() };
    }, { passive: true });

    els.viewerStage.addEventListener('touchend', (event) => {
      const start = viewer.touch;
      viewer.touch = null;
      if (!start || !viewer.open || viewer.entries.length <= 1) return;
      const touch = event.changedTouches && event.changedTouches[0];
      if (!touch) return;
      const dx = touch.clientX - start.x;
      const dy = touch.clientY - start.y;
      if (Date.now() - start.time < 700 && Math.abs(dx) > 50 && Math.abs(dx) > Math.abs(dy) * 1.4) {
        stepViewer(dx < 0 ? 1 : -1);
      }
    }, { passive: true });

    window.addEventListener('popstate', (event) => {
      // 手机返回键 / 浏览器后退：查看器打开时只关闭查看器，不离开当前目录
      if (viewer.open) {
        closeViewerNow();
        return;
      }
      if (!state.info) return;
      if (event.state && event.state.viewer) return; // 前进到已失效的查看器历史记录，保持列表
      navigate(readPathFromLocation(), false);
    });

    window.addEventListener('beforeunload', (event) => {
      if (upload.active > 0) {
        event.preventDefault();
        event.returnValue = '';
      }
    });

    bindDragAndDrop();
    document.addEventListener('keydown', onDocumentKeyDown);
  }

  init();
})();
