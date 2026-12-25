#!/usr/bin/env node
// Optional simulator verification for awa2wx using WeChat DevTools' automation endpoint.
//
// Prerequisites (see README.md):
//   1. WeChat DevTools installed + Security Settings -> Service Port ON + CLI token
//   2. Start automation in another terminal:
//        cli.bat auto --project <miniprogram dir> --auto-port 9424 --token <token>
//   3. npm install (in this folder), then:
//        node verify.mjs --ws ws://127.0.0.1:9424 --scenario basic
//        node verify.mjs --ws ws://127.0.0.1:9424 --scenario awalens --out ../../artifacts/devtools
//
// The script connects to the already-running automation endpoint, checks console/exceptions,
// drives simple interactions and saves simulator screenshots. It never stores tokens or AppIDs.
import path from 'node:path';
import { mkdirSync } from 'node:fs';
import automator from 'miniprogram-automator';

function parseArgs(argv) {
  const opts = { ws: process.env.MP_WS || 'ws://127.0.0.1:9424', scenario: 'basic', out: 'artifacts/devtools' };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--ws' && i + 1 < argv.length) opts.ws = argv[++i];
    else if (a === '--scenario' && i + 1 < argv.length) opts.scenario = argv[++i];
    else if (a === '--out' && i + 1 < argv.length) opts.out = argv[++i];
    else if (a === '--help' || a === '-h') {
      console.log('Usage: node verify.mjs [--ws ws://127.0.0.1:9424] [--scenario basic|awalens] [--out dir]');
      process.exit(0);
    }
  }
  return opts;
}

const sleep = ms => new Promise(r => setTimeout(r, ms));
const opts = parseArgs(process.argv.slice(2));
const outDir = path.resolve(process.cwd(), opts.out);
mkdirSync(outDir, { recursive: true });

const errors = [];
const logs = [];

async function waitForPage(mp) {
  let page = await mp.currentPage();
  for (let i = 0; !page && i < 20; i++) {
    await sleep(500);
    page = await mp.currentPage();
  }
  if (!page) throw new Error('no page loaded');
  return page;
}

async function runBasic(mp) {
  const page = await waitForPage(mp);
  await sleep(1500);
  const data = await page.data();
  console.log('page:', page.path);
  console.log('data keys:', Object.keys(data || {}).join(', '));
  const shot = path.join(outDir, 'page.png');
  await mp.screenshot({ path: shot });
  console.log('saved', shot);
}

async function runAwalens(mp) {
  let page = await waitForPage(mp);
  // Reset page state through the UI so repeated runs are deterministic even if the previous run left dark/table active.
  const resetTabs = await page.$$('.mp-tab');
  if (resetTabs.length) { await resetTabs[0].tap(); await sleep(300); }
  page = await mp.currentPage();
  const resetChips = await page.$$('.mp-chip');
  if (resetChips.length) { await resetChips[0].tap(); await sleep(300); }
  const resetTheme = await page.$('.mp-theme-btn');
  const pre = await page.data();
  if (pre.dark && resetTheme) { await resetTheme.tap(); await sleep(300); }
  if (page.path !== 'pages/overview/overview') {
    throw new Error('awalens scenario expects pages/overview/overview, got ' + page.path);
  }
  await sleep(2000);
  let data = await page.data();
  console.log('initial:', JSON.stringify({
    activeId: data.activeId, tab: data.tab, dark: data.dark,
    samples: data.samples && data.samples.length,
    insights: data.active && data.active.insights && data.active.insights.length,
    profiles: data.profiles && data.profiles.length,
    tableRows: data.table && data.table.rows && data.table.rows.length,
  }));
  if (data.activeId !== 'orders') throw new Error('expected initial sample orders');
  console.log('pageTitle:', await (await page.$('.mp-page-title')).text());
  await mp.screenshot({ path: path.join(outDir, 'overview.png') });

  // bottom tab -> table
  const tabs = await page.$$('.mp-tab');
  if (tabs.length !== 4) throw new Error('expected 4 bottom tabs, got ' + tabs.length);
  await tabs[1].tap();
  await sleep(500);
  page = await mp.currentPage();
  data = await page.data();
  if (data.tab !== 'table') throw new Error('tab switch failed: ' + data.tab);
  console.log('table:', JSON.stringify({ tab: data.tab, rows: data.table.rows.length, summary: data.tableSummary }));
  await mp.screenshot({ path: path.join(outDir, 'table.png') });

  // search in real input
  const input = await page.$('.mp-search');
  if (!input) throw new Error('search input not found');
  await input.input('华东');
  await sleep(500);
  data = await page.data();
  if (data.search !== '华东' || !data.table.rows.length) throw new Error('search failed: ' + JSON.stringify({ search: data.search, rows: data.table.rows.length }));
  const match = /匹配\s*(\d+)\s*行/.exec(data.tableSummary || '');
  if (!match) throw new Error('unexpected search summary: ' + data.tableSummary);
  console.log('search:', JSON.stringify({ rows: data.table.rows.length, matched: Number(match[1]) }));
  await mp.screenshot({ path: path.join(outDir, 'search.png') });

  // back to overview, switch sample, toggle dark theme
  await (await page.$$('.mp-tab'))[0].tap();
  await sleep(400);
  page = await mp.currentPage();
  const chips = await page.$$('.mp-chip');
  if (chips.length < 2) throw new Error('sample chips not found');
  await chips[1].tap();
  await sleep(400);
  await (await page.$('.mp-theme-btn')).tap();
  await sleep(600);
  data = await page.data();
  if (data.activeId !== 'saas' || data.dark !== true) throw new Error('sample/theme switch failed: ' + JSON.stringify({ activeId: data.activeId, dark: data.dark }));
  console.log('sample+theme:', JSON.stringify({ activeId: data.activeId, dark: data.dark, title: await (await page.$('.mp-page-title')).text() }));
  await mp.screenshot({ path: path.join(outDir, 'dark.png') });
}

(async () => {
  let mp;
  try {
    mp = await automator.connect({ wsEndpoint: opts.ws });
    mp.on('console', msg => logs.push(msg));
    mp.on('exception', e => errors.push(e));
    if (opts.scenario === 'awalens') await runAwalens(mp);
    else if (opts.scenario === 'basic') await runBasic(mp);
    else throw new Error('unknown scenario: ' + opts.scenario);
    if (errors.length) throw new Error('WeChat DevTools reported exceptions: ' + JSON.stringify(errors).slice(0, 1000));
    console.log('OK devtools-verify: scenario=' + opts.scenario + ', exceptions=0, consoleLogs=' + logs.length);
  } catch (err) {
    console.error('FAILED devtools-verify:', err && err.stack || err);
    process.exitCode = 1;
  } finally {
    if (mp) {
      try { await mp.disconnect(); } catch { /* ignore */ }
    }
  }
})();
