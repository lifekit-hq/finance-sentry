#!/usr/bin/env node
/*
 * Render harness for docs/harness/scorecard.html — test support, not shipped.
 *
 * Executes the page's own <script> blocks against a minimal document stub so the Python tests can
 * assert what the page renders from the embedded summary JSON. No DOM library: the page touches only
 * document.getElementById, .textContent and .innerHTML, so the stub below is the whole surface.
 *
 * Usage:  node scorecard_dom.js <page.html> [outcome-metrics.json]
 * The optional file is what fetch("outcome-metrics.json") answers; without it the fetch answers 404.
 * Output: {"elements": {"<id>": "<innerHTML>"}, "errors": ["..."]} on stdout.
 */
"use strict";
const fs = require("fs");

const page = fs.readFileSync(process.argv[2], "utf8");

const jsonBlock = page.match(/<script type="application\/json" id="summary">([\s\S]*?)<\/script>/);
const programs = [...page.matchAll(/<script(?![^>]*\btype=)[^>]*>([\s\S]*?)<\/script>/g)].map((m) => m[1]);

// One stub per id the page declares, so a new section needs no change here.
const elements = {};
for (const m of page.matchAll(/\bid="([^"]+)"/g)) {
  elements[m[1]] = { id: m[1], innerHTML: "", textContent: "" };
}
if (jsonBlock && elements.summary) elements.summary.textContent = jsonBlock[1];

const metricsPath = process.argv[3];
global.fetch = async () => metricsPath
  ? { ok: true, json: async () => JSON.parse(fs.readFileSync(metricsPath, "utf8")) }
  : { ok: false, status: 404, json: async () => ({}) };

global.document = { getElementById: (id) => elements[id] || null };

const errors = [];
for (const src of programs) {
  try {
    new Function(src)();
  } catch (err) {
    errors.push(String((err && err.stack) || err));
  }
}

// fetch answers on a later tick, so let the page's promise chains settle before reading the elements.
setTimeout(() => {
  const out = { elements: {}, errors };
  for (const [id, el] of Object.entries(elements)) out.elements[id] = el.innerHTML;
  process.stdout.write(JSON.stringify(out));
}, 0);
