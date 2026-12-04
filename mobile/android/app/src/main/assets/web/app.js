// FieldKit Mobile's screens. Data comes from FieldKit on the PC through the app
// (window.FieldKitApp); everything shown is set as text, never as markup.
(function () {
  "use strict";
  var app = window.FieldKitApp || null; // missing when the page is opened in a browser for design work
  var $ = function (id) { return document.getElementById(id); };
  var state = { paired: false, pc: "", data: null, receivedAt: 0, tab: "find", scope: null, syncing: false, problem: null };

  // ---- Ages: the same rules as FieldKit on the PC (Age.cs) ----
  function minutesSince(iso) { return Math.max(0, (Date.now() - new Date(iso).getTime()) / 60000); }
  function ago(min) {
    min = Math.floor(min);
    if (min < 1) return "just now";
    if (min < 60) return min + "m ago";
    var h = Math.floor(min / 60);
    return h < 48 ? h + "h " + (min % 60) + "m ago" : Math.floor(h / 24) + "d ago";
  }
  function freshness(min) { return min < 60 ? "fresh" : min < 360 ? "aging" : "stale"; }
  function num(n) { return Number(n).toLocaleString("en-US"); }
  function title(s) { return s.name ? s.type + " · " + s.name : s.type; }

  function el(tag, cls, text) {
    var e = document.createElement(tag);
    if (cls) e.className = cls;
    if (text != null) e.textContent = text;
    return e;
  }
  function ageBadge(iso) {
    var m = minutesSince(iso), f = freshness(m);
    var span = el("span", "age " + f);
    span.appendChild(el("b", null, f.toUpperCase()));
    span.appendChild(document.createTextNode(" " + ago(m)));
    return span;
  }

  function piles() { return (state.data && state.data.stockpiles) || []; }

  // ---- 02 Item locator: freshest copy first, then the larger quantity (Locator.cs) ----
  function renderFind() {
    var q = $("q").value.trim().toLowerCase(), hits = [];
    piles().forEach(function (e) {
      if (state.scope && e.key !== state.scope) return;
      e.stockpile.items.forEach(function (it) { if (!q || it.item.toLowerCase().indexOf(q) >= 0) hits.push({ it: it, e: e }); });
    });
    hits.sort(function (a, b) {
      return new Date(b.e.capturedAt) - new Date(a.e.capturedAt) || b.it.quantity - a.it.quantity || (a.it.item < b.it.item ? -1 : 1);
    });
    var scoped = piles().filter(function (e) { return e.key === state.scope; })[0];
    $("scope").hidden = !scoped;
    if (scoped) $("scopeText").textContent = "In " + title(scoped.stockpile) + ", " + scoped.stockpile.town;
    $("onHand").textContent = num(hits.reduce(function (s, h) { return s + h.it.quantity; }, 0));
    var places = {}; hits.forEach(function (h) { places[h.e.key] = 1; });
    $("locations").textContent = num(Object.keys(places).length);
    $("findEmpty").hidden = hits.length > 0;
    $("findEmpty").textContent = piles().length === 0 ? "Items show up here once you copy a stockpile in Foxhole and this phone syncs." : "No captured stockpile has that item.";
    var list = $("hits"); list.textContent = "";
    hits.slice(0, 200).forEach(function (h) {
      var li = el("li", "row");
      var name = el("div", "name", h.it.item);
      if (h.it.crated) name.appendChild(el("span", "crate", "CRATED"));
      li.appendChild(name);
      li.appendChild(el("div", "qty", num(h.it.quantity)));
      li.appendChild(el("div", "sub", title(h.e.stockpile) + " · " + h.e.stockpile.town + ", " + h.e.stockpile.hex));
      li.appendChild(ageBadge(h.e.capturedAt));
      list.appendChild(li);
    });
  }

  // ---- 01 Stockpile copies: newest first; tap one to see its contents in Find ----
  function renderCopies() {
    var all = piles().slice().sort(function (a, b) { return new Date(b.capturedAt) - new Date(a.capturedAt); });
    $("pileCount").textContent = num(all.length);
    $("copyCount").textContent = num(all.reduce(function (s, e) { return s + e.copies; }, 0));
    $("copiesEmpty").hidden = all.length > 0;
    var list = $("piles"); list.textContent = "";
    all.forEach(function (e) {
      var li = el("li", "row tap" + (minutesSince(e.capturedAt) < 2 ? " new" : ""));
      li.tabIndex = 0;
      li.setAttribute("role", "button");
      li.appendChild(el("div", "name", title(e.stockpile)));
      li.appendChild(el("div", "qty", "×" + e.copies));
      li.appendChild(el("div", "sub", e.stockpile.town + ", " + e.stockpile.hex));
      li.appendChild(ageBadge(e.capturedAt));
      var changes = (e.changes || []).slice().sort(function (a, b) { return Math.abs(b.delta) - Math.abs(a.delta); }).slice(0, 3);
      if (changes.length) {
        var d = el("div", "deltas");
        changes.forEach(function (c) {
          d.appendChild(el("span", c.delta > 0 ? "up" : "down", (c.delta > 0 ? "+" : "−") + num(Math.abs(c.delta)) + " " + c.item + (c.crated ? " (crates)" : "")));
        });
        li.appendChild(d);
      }
      var open = function () { state.scope = e.key; $("q").value = ""; show("find"); };
      li.addEventListener("click", open);
      li.addEventListener("keydown", function (ev) { if (ev.key === "Enter" || ev.key === " ") { ev.preventDefault(); open(); } });
      list.appendChild(li);
    });
  }

  function renderSync() {
    var btn = $("sync"), dot = $("syncDot"), text = $("syncText");
    btn.hidden = !state.paired;
    if (state.syncing) { dot.className = "dot busy"; text.textContent = "Syncing…"; return; }
    if (state.problem === "unreachable") { dot.className = "dot stale"; text.textContent = "Can't reach PC"; return; }
    if (!state.receivedAt) { dot.className = "dot"; text.textContent = "Sync"; return; }
    var m = (Date.now() - state.receivedAt) / 60000;
    dot.className = "dot " + freshness(m);
    text.textContent = "Synced " + ago(m);
  }

  function renderMore() {
    $("pcName").textContent = state.pc;
    $("lastSync").textContent = state.receivedAt ? "Last synced " + ago((Date.now() - state.receivedAt) / 60000) + "." : "Not synced yet.";
  }

  function show(tab) {
    state.tab = tab;
    $("pair").hidden = state.paired;
    $("tabs").hidden = !state.paired;
    ["find", "copies", "more"].forEach(function (t) { $(t).hidden = !state.paired || t !== tab; });
    Array.prototype.forEach.call(document.querySelectorAll("[data-tab]"), function (b) { b.classList.toggle("on", b.getAttribute("data-tab") === tab); });
    render();
  }

  function render() {
    renderSync();
    if (!state.paired) return;
    if (state.tab === "find") renderFind();
    if (state.tab === "copies") renderCopies();
    if (state.tab === "more") renderMore();
  }

  var toastTimer = null;
  function toast(text) {
    var t = $("toast"); t.textContent = text; t.hidden = false;
    clearTimeout(toastTimer); toastTimer = setTimeout(function () { t.hidden = true; }, 6000);
  }

  function sync() {
    if (!app || !state.paired || state.syncing) return;
    state.syncing = true; renderSync();
    app.sync();
  }

  function load(cachedText) {
    if (!cachedText) return;
    try { var c = JSON.parse(cachedText); state.data = c.data; state.receivedAt = c.receivedAt; } catch (e) { /* ignore a broken cache */ }
  }

  // ---- Called by the app ----
  window.fk = {
    synced: function (text) { state.syncing = false; state.problem = null; load(text); render(); },
    failed: function (why, pc) {
      state.syncing = false; state.problem = why; render();
      if (why === "unpaired") toast("This phone isn't paired with " + pc + " anymore. Unpair it under Pairing, then scan the new code.");
      else if (why === "unreachable") toast("Can't reach " + pc + ". Is FieldKit open with FieldKit Mobile turned on, and is this phone on the same Wi-Fi?");
      else toast("FieldKit sent something this version can't read. Update FieldKit Mobile.");
    },
    paired: function (ok, pcOrError) {
      if (ok) { state.paired = true; state.pc = pcOrError; $("pairError").hidden = true; show("find"); }
      else if (pcOrError) { $("pairError").textContent = pcOrError; $("pairError").hidden = false; }
      else { state.paired = false; state.pc = ""; state.data = null; state.receivedAt = 0; show("find"); }
    },
    resumed: function () { sync(); }
  };

  // ---- Wiring ----
  $("q").addEventListener("input", renderFind);
  $("showAll").addEventListener("click", function () { state.scope = null; renderFind(); });
  $("sync").addEventListener("click", sync);
  $("scan").addEventListener("click", function () { if (app) app.scan(); });
  $("pasteLink").addEventListener("click", function () { if (app) app.pair($("link").value); });
  $("unpair").addEventListener("click", function () { if (app) app.unpair(); });
  Array.prototype.forEach.call(document.querySelectorAll("[data-tab]"), function (b) {
    b.addEventListener("click", function () { show(b.getAttribute("data-tab")); });
  });

  if (app) {
    var s = JSON.parse(app.state());
    state.paired = s.paired; state.pc = s.pc; load(s.cached);
  } else if (window.FK_DEMO) {
    state.paired = true; state.pc = window.FK_DEMO.pc; state.data = window.FK_DEMO; state.receivedAt = Date.now() - 60000;
  }
  show("find");
  sync();
  setInterval(function () { if (!document.hidden) sync(); }, 60000);
  setInterval(render, 30000);
})();
