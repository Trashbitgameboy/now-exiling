// ==UserScript==
// @name         PoE Bug Post Vorlage
// @namespace    now-exiling
// @version      1.4
// @description  Trägt Bug-ID, Screenshots und Systeminfos in einen neuen PoE-Forumbeitrag ein. Sendet nichts ab.
// @match        https://*.pathofexile.com/*
// @match        https://pathofexile2.com/*
// @match        https://*.pathofexile2.com/*
// @grant        none
// Getrennt von der Seite ausführen, damit deren Sicherheitsregeln das Skript nicht blockieren.
// @sandbox      DOM
// @run-at       document-start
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

  // Sofort lesen, bevor die Seite die Adresse umschreibt. Übersteht auch den Umweg über die Anmeldung.
  const params = new URLSearchParams(location.hash.slice(1));
  if (/^\d{4,12}$/.test(params.get('bugid') || '')) {
    sessionStorage.setItem(KEY, JSON.stringify({
      id: params.get('bugid'),
      images: params.getAll('img').filter((u) => /^https:\/\/i\.ibb\.co\/[\w./-]+$/.test(u)),
      system: (params.get('sys') || '').replace(/[[\]]/g, '').slice(0, 1000),
      failed: parseInt(params.get('failed'), 10) || 0,
      time: Date.now(),
    }));
    history.replaceState(history.state, '', location.pathname + location.search);
  }

  const poe2 = location.hostname.endsWith('pathofexile2.com');
  const onForm = () => location.pathname.startsWith(poe2 ? '/community/new-post' : '/forum/new-thread/');

  const load = () => {
    try {
      const data = JSON.parse(sessionStorage.getItem(KEY));
      return data && Date.now() - data.time <= MAX_AGE ? data : null;
    } catch (e) { return null; }
  };

  const visible = (el) => el.getClientRects().length > 0;
  const area = (el) => el.offsetWidth * el.offsetHeight;

  // Text ist das größte mehrzeilige Feld, Titel das letzte Textfeld davor (nicht die Suche im Seitenkopf).
  function findFields() {
    const all = [...document.querySelectorAll('input:not([type]), input[type="text"], textarea, [contenteditable="true"]')]
      .filter((el) => visible(el) && !el.id.startsWith('poe-bug'));
    const body = all.filter((el) => el.tagName !== 'INPUT').sort((a, b) => area(b) - area(a))[0];
    const title = all.slice(0, all.indexOf(body)).pop();
    return body && title ? { title, body } : null;
  }

  function fill(el, text) {
    if (el.isContentEditable) {
      if (el.textContent.trim()) return;
      el.focus();
      document.execCommand('insertText', false, text);
      return;
    }
    if (el.value.trim()) return; // never overwrite existing text
    // Über den ursprünglichen Setter, sonst übersehen Frameworks wie React die Änderung.
    Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set.call(el, text);
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
  }

  function panel(id, tag, css) {
    let el = document.getElementById(id);
    if (!el) {
      el = document.createElement(tag);
      el.id = id;
      el.style.cssText = `position:fixed;z-index:99999;background:#fff;color:#000;padding:8px;${css}`;
      document.body.appendChild(el);
    }
    return el;
  }

  function status(text) {
    const note = panel('poe-bug-note', 'div', 'bottom:10px;left:10px;max-width:360px;cursor:pointer');
    note.textContent = `PoE-Bug-Skript: ${text} (Klick schließt)`;
    note.onclick = () => note.remove();
  }

  function showFallback(data) {
    const box = panel('poe-bug-fallback', 'textarea', 'top:10px;right:10px;width:360px;height:220px');
    box.value = `${titleFor(data.id)}\n\n${bodyFor(data)}`;
    box.select();
  }

  // Die PoE-2-Seite baut das Formular nachträglich auf und wechselt Seiten ohne Neuladen.
  let tries = 0;
  let empty = false;
  const timer = setInterval(() => {
    if (!document.body || !onForm()) return;
    const data = load();
    if (!data) {
      if (!empty) status('keine Bug-Daten erhalten. Bitte /bug im Spiel neu ausführen.');
      empty = true;
      return;
    }
    const f = findFields();
    if (f) {
      clearInterval(timer);
      // Kurz warten, bis die Seite ihr Formular fertig eingerichtet hat.
      setTimeout(() => {
        fill(f.title, titleFor(data.id));
        fill(f.body, bodyFor(data));
        sessionStorage.removeItem(KEY);
        status(data.failed
          ? `ausgefüllt, aber ${data.failed} Screenshot(s) konnten nicht hochgeladen werden.`
          : 'ausgefüllt.');
      }, 500);
    } else if (++tries === 40) {
      clearInterval(timer);
      status('Formularfelder nicht gefunden, Text oben rechts zum Kopieren.');
      showFallback(data);
    }
  }, 250);
})();
