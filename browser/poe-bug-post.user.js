// ==UserScript==
// @name         PoE Bug Post Vorlage
// @namespace    now-exiling
// @version      1.1
// @description  Trägt Bug-ID, Screenshots und Systeminfos in einen neuen PoE-Forumbeitrag ein. Sendet nichts ab.
// @match        https://*.pathofexile.com/*
// @match        https://pathofexile2.com/*
// @match        https://*.pathofexile2.com/*
// @grant        none
// @run-at       document-end
// ==/UserScript==

(function () {
  'use strict';

  const titleFor = (id) => `Bug Report ID: #${id} - `;
  const bodyFor = ({ id, images, system }) => {
    let text = `Bug Report ID: #${id}\n\nWhat happened:\n\n\nWhat I expected:\n\n\nSteps to reproduce:\n\n`;
    if (images.length) text += `\nScreenshots:\n${images.map((u) => `[img]${u}[/img]`).join('\n')}\n`;
    if (system) text += `\nSystem information:\n${system}\n`;
    return text;
  };

  const KEY = 'poeBugPoster';
  const MAX_AGE = 15 * 60 * 1000;

  // Remember the ID so it survives a detour through the login page.
  const params = new URLSearchParams(location.hash.slice(1));
  if (/^\d{4,12}$/.test(params.get('bugid') || '')) {
    sessionStorage.setItem(KEY, JSON.stringify({
      id: params.get('bugid'),
      images: params.getAll('img').filter((u) => /^https:\/\/i\.ibb\.co\/[\w./-]+$/.test(u)),
      system: (params.get('sys') || '').replace(/[[\]]/g, '').slice(0, 1000),
      failed: parseInt(params.get('failed'), 10) || 0,
      time: Date.now(),
    }));
    history.replaceState(null, '', location.pathname + location.search);
  }

  // Das Formular der PoE-2-Website ist nicht bekannt: dort nur den Text zum Kopieren zeigen.
  const poe2 = location.hostname.endsWith('pathofexile2.com');
  if (!poe2 && !location.pathname.startsWith('/forum/new-thread/')) return;

  let saved = null;
  try { saved = JSON.parse(sessionStorage.getItem(KEY)); } catch (e) { /* ignore */ }
  if (!saved || Date.now() - saved.time > MAX_AGE) return;
  const id = saved.id;

  function findFields() {
    const body = document.querySelector('textarea[name="content"]') ||
      [...document.querySelectorAll('form textarea')].find((t) => t.offsetParent !== null);
    if (!body || !body.form) return null;
    const title = body.form.querySelector('input[name="title"], input[name="subject"]') ||
      body.form.querySelector('input[type="text"], input:not([type])');
    return title ? { title, body } : null;
  }

  function fill(el, text) {
    if (el.value.trim()) return; // never overwrite existing text
    el.value = text;
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
  }

  function showFallback() {
    const box = document.createElement('textarea');
    box.id = 'poe-bug-fallback';
    box.value = `${titleFor(id)}\n\n${bodyFor(saved)}`;
    box.style.cssText =
      'position:fixed;top:10px;right:10px;width:360px;height:220px;z-index:99999;background:#fff;color:#000;padding:8px';
    document.body.appendChild(box);
    box.select();
  }

  function showUploadError() {
    const note = document.createElement('div');
    note.id = 'poe-bug-note';
    note.textContent = `${saved.failed} Screenshot(s) konnten nicht hochgeladen werden. (Klick schließt)`;
    note.style.cssText =
      'position:fixed;top:10px;left:10px;max-width:360px;z-index:99999;background:#fff;color:#000;padding:10px;cursor:pointer';
    note.onclick = () => note.remove();
    document.body.appendChild(note);
  }

  if (poe2) {
    sessionStorage.removeItem(KEY);
    showFallback();
    if (saved.failed) showUploadError();
    return;
  }

  let tries = 0;
  (function attempt() {
    const f = findFields();
    if (f) {
      fill(f.title, titleFor(id));
      fill(f.body, bodyFor(saved));
      sessionStorage.removeItem(KEY);
      if (saved.failed) showUploadError();
      f.title.focus();
      f.title.setSelectionRange(f.title.value.length, f.title.value.length);
    } else if (++tries < 20) {
      setTimeout(attempt, 250);
    } else if (!document.querySelector('input[type="password"]')) {
      showFallback();
    }
  })();
})();
