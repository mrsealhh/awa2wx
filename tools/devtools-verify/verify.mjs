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
//        node verify.mjs --ws ws://127.0.0.1:9424 --scenario todo --out ../../artifacts/devtools-todo
//        node verify.mjs --ws ws://127.0.0.1:9424 --scenario pigdesk --out ../../artifacts/devtools-pigdesk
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
      console.log('Usage: node verify.mjs [--ws ws://127.0.0.1:9424] [--scenario basic|awalens|todo|notes|pigdesk] [--out dir]');
      process.exit(0);
    }
  }
  return opts;
}

const sleep = ms => new Promise(r => setTimeout(r, ms));
const opts = parseArgs(process.argv.slice(2));
const outDir = path.resolve(process.cwd(), opts.out);
mkdirSync(outDir, { recursive: true });

async function runTodo(mp) {
  let page = await waitForPage(mp);
  if (page.path !== 'pages/todo/todo') throw new Error('todo scenario expects pages/todo/todo, got ' + page.path);
  await sleep(1500);
  let data = await page.data();
  if (data.TotalCount !== 3 || data.ActiveCount !== 2 || data.DoneCount !== 1) {
    throw new Error('unexpected initial todo state: ' + JSON.stringify({ TotalCount: data.TotalCount, ActiveCount: data.ActiveCount, DoneCount: data.DoneCount }));
  }
  console.log('initial:', JSON.stringify({ summary: data.Summary, visible: data.VisibleItems && data.VisibleItems.length }));
  await mp.screenshot({ path: path.join(outDir, 'todo-overview.png') });

  // input + add (C# string.Trim, List.Add, setData diff)
  const input = await page.$('.todo-input');
  if (!input) throw new Error('todo input not found');
  await input.input('从 C# 编译的待办');
  await sleep(400);
  await (await page.$('.add-btn')).tap();
  await sleep(500);
  data = await page.data();
  if (data.TotalCount !== 4 || data.NewTitle !== '' || data.VisibleItems.length !== 4) {
    throw new Error('add todo failed: ' + JSON.stringify({ TotalCount: data.TotalCount, NewTitle: data.NewTitle, visible: data.VisibleItems && data.VisibleItems.length }));
  }
  console.log('after add:', JSON.stringify({ summary: data.Summary, last: data.VisibleItems[3] }));
  await mp.screenshot({ path: path.join(outDir, 'todo-added.png') });

  // toggle first item + filter done
  const checks = await page.$$('.check');
  if (!checks.length) throw new Error('checkbox not found');
  await checks[0].tap();
  await sleep(500);
  data = await page.data();
  if (data.DoneCount !== 2 || data.ActiveCount !== 2) {
    throw new Error('toggle todo failed: ' + JSON.stringify({ ActiveCount: data.ActiveCount, DoneCount: data.DoneCount }));
  }
  const chips = await page.$$('.filter-chip');
  if (chips.length < 3) throw new Error('filter chips not found');
  await chips[2].tap();
  await sleep(500);
  data = await page.data();
  if (data.Filter !== 2 || data.VisibleItems.length !== 2) {
    throw new Error('filter todo failed: ' + JSON.stringify({ Filter: data.Filter, visible: data.VisibleItems && data.VisibleItems.length }));
  }
  console.log('after toggle+filter:', JSON.stringify({ summary: data.Summary, filter: data.Filter, visible: data.VisibleItems.length }));
  await mp.screenshot({ path: path.join(outDir, 'todo-filter.png') });
}

async function runNotes(mp) {
  let page = await waitForPage(mp);
  if (page.path !== 'pages/notes/notes') throw new Error('notes scenario expects pages/notes/notes, got ' + page.path);
  await sleep(1500);
  let data = await page.data();
  if (data.Title !== 'Field Notes') throw new Error('unexpected notes title: ' + data.Title);
  const before = (data.VisibleNotes || []).length;
  console.log('initial:', JSON.stringify({ notes: before, summary: data.Summary, footer: data.Footer }));
  await mp.screenshot({ path: path.join(outDir, 'notes-overview.png') });

  // input + Add (@code C# component: Regex + int.TryParse(out var) + async Wx.SetStorage)
  const input = await page.$('.input');
  if (!input) throw new Error('notes input not found');
  await input.input('实机验证 #bug !2');
  await sleep(400);
  await (await page.$('.btn-primary')).tap();
  await sleep(800);
  data = await page.data();
  if (!data.HasNotes || (data.VisibleNotes || []).length !== before + 1) {
    throw new Error('add note failed: ' + JSON.stringify({ hasNotes: data.HasNotes, visible: data.VisibleNotes && data.VisibleNotes.length, expected: before + 1 }));
  }
  const top = data.VisibleNotes[0];
  if (top.Title !== '实机验证 #bug' || top.Priority !== 2 || top.Kind !== 2) {
    throw new Error('note parsing failed: ' + JSON.stringify(top));
  }
  console.log('after add:', JSON.stringify({ summary: data.Summary, top: { title: top.Title, priority: top.Priority, kind: top.Kind } }));
  await mp.screenshot({ path: path.join(outDir, 'notes-added.png') });

  // tap note -> async Toggle(n.Id) via __event dataset
  await (await page.$('.note-main')).tap();
  await sleep(600);
  data = await page.data();
  if (data.VisibleNotes[0].Done !== true) throw new Error('toggle note failed: ' + JSON.stringify(data.VisibleNotes[0]));
  console.log('after toggle:', JSON.stringify({ summary: data.Summary, done: data.VisibleNotes[0].Done }));

  // filter chip -> SetFilter(f.Kind) with dataset string -> int conversion
  const chips = await page.$$('.chip');
  if (chips.length < 5) throw new Error('expected 4 filter chips + clear chip, got ' + chips.length);
  await chips[2].tap();
  await sleep(500);
  data = await page.data();
  if (!data.Filters[2].ActiveClass.includes('active') || !(data.VisibleNotes || []).every(n => n.Kind === 2)) {
    throw new Error('filter bug failed: ' + JSON.stringify({ filter: data.Filters[2], visible: data.VisibleNotes && data.VisibleNotes.map(n => n.Kind) }));
  }
  console.log('after filter:', JSON.stringify({ summary: data.Summary, visible: data.VisibleNotes.length, footer: data.Footer }));
  await mp.screenshot({ path: path.join(outDir, 'notes-filter.png') });
  await chips[0].tap();
  await sleep(300);
}

function assertPigdesk(cond, msg) {
  if (!cond) throw new Error(msg);
}

async function tapPigdeskText(page, selector, text) {
  const els = await page.$$(selector);
  for (const el of els) {
    const t = ((await el.text()) || '').trim();
    if (t.includes(text)) {
      await el.tap();
      await sleep(450);
      return;
    }
  }
  throw new Error(`pigdesk tap target not found: ${selector} / ${text}`);
}

async function runPigdesk(mp) {
  // Reset storage between runs so initial state assertions are deterministic.
  // Mock setStorage while reLaunching so the old page's OnUnload save cannot write state back.
  await mp.mockWxMethod('setStorage', function () {});
  try {
    await mp.callWxMethod('clearStorageSync');
    await mp.reLaunch('/pages/desk/desk');
    await sleep(1500);
  } finally {
    await mp.restoreWxMethod('setStorage');
  }
  const page = await waitForPage(mp);
  assertPigdesk(page.path === 'pages/desk/desk', 'pigdesk scenario expects pages/desk/desk, got ' + page.path);
  let data = await page.data();
  console.log('pigdesk initial:', JSON.stringify({
    header: data.HeaderTitle,
    member: data.MemberName,
    coins: data.PetCoinsText,
    menu: (data.DishItems || []).length,
    tabs: (data.Tabs || []).length,
    sheet: data.HasSheet,
    notice: data.NoticeText,
  }));
  assertPigdesk(data.HeaderTitle === '猪事办', 'unexpected header title: ' + data.HeaderTitle);
  assertPigdesk(data.MemberName === '小猪同学', 'unexpected member name: ' + data.MemberName);
  assertPigdesk(data.PetCoinsText === '15 猪币', 'unexpected initial coins: ' + data.PetCoinsText);
  assertPigdesk((data.DishItems || []).length === 12, 'expected 12 dishes');
  assertPigdesk((data.Tabs || []).length === 5, 'expected 5 tabs');
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-01-home.png') });

  // Meal approval -> decision -> carry into bill -> keypad -> filed receipt -> ledger.
  await (await page.$('.request')).tap();
  await sleep(500);
  data = await page.data();
  assertPigdesk(data.SheetKind === 'decision', 'expected decision sheet, got ' + data.SheetKind);
  const dish = data.DecisionDish;
  console.log('pigdesk decision:', JSON.stringify({ dish, canReview: data.DecisionCanReview }));
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-02-decision.png') });
  await tapPigdeskText(page, '.sheet .actions .tap', '去记账');
  data = await page.data();
  assertPigdesk(data.SheetKind === 'bill', 'expected bill sheet, got ' + data.SheetKind);
  assertPigdesk(data.BillTitleValue === dish, 'meal dish not carried into bill: ' + data.BillTitleValue);
  for (const key of ['1', '8', '.', '8']) {
    await tapPigdeskText(page, '.digit', key);
    await sleep(120);
  }
  data = await page.data();
  assertPigdesk(data.BillAmountDisplay === '18.8', 'keypad amount mismatch: ' + data.BillAmountDisplay);
  await tapPigdeskText(page, '.sheet .segment .option', '购物');
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-03-bill.png') });
  await tapPigdeskText(page, '.sheet .tap.action.primary', '确认入账');
  await sleep(500);
  data = await page.data();
  assertPigdesk(data.SheetKind === 'filed', 'expected filed sheet, got ' + data.SheetKind);
  assertPigdesk(data.FiledAmount === '¥ 18.80', 'filed amount mismatch: ' + data.FiledAmount);
  console.log('pigdesk filed:', JSON.stringify({ title: data.FiledTitle, amount: data.FiledAmount, detail: data.FiledDetail }));
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-04-filed.png') });
  await tapPigdeskText(page, '.sheet .actions .tap', '查看账本');
  await sleep(500);
  data = await page.data();
  assertPigdesk(data.IsLedgerTab === true, 'ledger tab not active');
  assertPigdesk(data.LedgerTotalText === '¥ 18.80', 'ledger total mismatch: ' + data.LedgerTotalText);
  assertPigdesk(data.LedgerRows && data.LedgerRows.length === 1, 'ledger rows mismatch');
  console.log('pigdesk ledger:', JSON.stringify({
    total: data.LedgerTotalText,
    bars: (data.LedgerBars || []).length,
    slices: (data.SliceViews || []).length,
  }));
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-05-ledger.png') });

  // Tabs: focus, pet, mine.
  let tabs = await page.$$('.tab');
  await tabs[1].tap();
  await sleep(500);
  data = await page.data();
  assertPigdesk(data.IsFocusTab === true && data.ClockText === '25:00', 'focus tab mismatch');
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-06-focus.png') });
  tabs = await page.$$('.tab');
  await tabs[3].tap();
  await sleep(500);
  data = await page.data();
  assertPigdesk(data.IsPetTab === true, 'pet tab not active');
  await tapPigdeskText(page, '.actions .tap', '摸摸头');
  data = await page.data();
  assertPigdesk(data.PetMoodText.includes('摸头'), 'pet pat reaction missing: ' + data.PetMoodText);
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-07-pet.png') });
  tabs = await page.$$('.tab');
  await tabs[4].tap();
  await sleep(500);
  data = await page.data();
  assertPigdesk(data.IsMineTab === true, 'mine tab not active');
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-08-mine.png') });

  // Export member card via Wx.ExportCardPng bridge (real offscreen canvas + canvasToTempFilePath).
  // The first album save in DevTools shows a native permission dialog that automator cannot dismiss,
  // so only saveImageToPhotosAlbum is stubbed inside the app context for this run.
  await mp.evaluate(() => {
    globalThis.__pigdeskOrigSave = wx.saveImageToPhotosAlbum;
    wx.saveImageToPhotosAlbum = function (opts) {
      const res = { errMsg: 'saveImageToPhotosAlbum:ok' };
      if (opts && typeof opts.success === 'function') opts.success(res);
      if (opts && typeof opts.complete === 'function') opts.complete(res);
    };
  });
  try {
    await tapPigdeskText(page, '.page .actions .tap', '保存会员证图片');
    await sleep(2000);
  } finally {
    await mp.evaluate(() => {
      if (globalThis.__pigdeskOrigSave) wx.saveImageToPhotosAlbum = globalThis.__pigdeskOrigSave;
    });
  }
  data = await page.data();
  console.log('pigdesk export:', JSON.stringify({ notice: data.NoticeText, sheetError: data.SheetError }));
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-09-export.png') });
  assertPigdesk((data.NoticeText || '').includes('会员证图片已保存'), 'member card export notice missing: ' + data.NoticeText);

  // Archive + receipt + sleep sheet.
  await tapPigdeskText(page, '.mine-links .setting', '综合档案室');
  await sleep(500);
  data = await page.data();
  assertPigdesk(data.SheetKind === 'archive', 'archive sheet not open');
  assertPigdesk((data.ArchiveRows || []).length >= 2, 'archive rows missing');
  await tapPigdeskText(page, '.sheet .entry', dish);
  await sleep(500);
  data = await page.data();
  assertPigdesk(data.SheetKind === 'receipt', 'receipt sheet not open');
  console.log('pigdesk receipt:', JSON.stringify({
    meal: data.ReceiptIsMeal,
    result: data.ReceiptResult,
    note: data.ReceiptNote,
  }));
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-10-receipt.png') });
  await tapPigdeskText(page, '.sheet-bar .tool', '×');
  await sleep(300);
  await tapPigdeskText(page, '.mine-links .setting', '睡务管理处');
  await sleep(500);
  data = await page.data();
  assertPigdesk(data.SheetKind === 'sleep', 'sleep sheet not open');
  await mp.screenshot({ path: path.join(outDir, 'pigdesk-11-sleep.png') });
}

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
    activeId: data.ActiveId, tab: data.Tab, dark: data.Dark,
    samples: data.Samples && data.Samples.length,
    insights: data.Active && data.Active.Insights && data.Active.Insights.length,
    profiles: data.Profiles && data.Profiles.length,
    tableRows: data.Table && data.Table.Rows && data.Table.Rows.length,
  }));
  if (data.ActiveId !== 'orders') throw new Error('expected initial sample orders');
  console.log('pageTitle:', await (await page.$('.mp-page-title')).text());
  await mp.screenshot({ path: path.join(outDir, 'overview.png') });

  // bottom tab -> table
  const tabs = await page.$$('.mp-tab');
  if (tabs.length !== 4) throw new Error('expected 4 bottom tabs, got ' + tabs.length);
  await tabs[1].tap();
  await sleep(500);
  page = await mp.currentPage();
  data = await page.data();
  if (data.Tab !== 'table') throw new Error('tab switch failed: ' + data.Tab);
  console.log('table:', JSON.stringify({ tab: data.Tab, rows: data.Table.Rows.length, summary: data.Table.Summary }));
  await mp.screenshot({ path: path.join(outDir, 'table.png') });

  // search in real input
  const input = await page.$('.mp-search');
  if (!input) throw new Error('search input not found');
  await input.input('华东');
  await sleep(500);
  data = await page.data();
  if (data.Search !== '华东' || !data.Table.Rows.length) throw new Error('search failed: ' + JSON.stringify({ search: data.Search, rows: data.Table.Rows.length }));
  const match = /匹配\s*(\d+)\s*行/.exec(data.Table.Summary || '');
  if (!match) throw new Error('unexpected search summary: ' + data.Table.Summary);
  console.log('search:', JSON.stringify({ rows: data.Table.Rows.length, matched: Number(match[1]) }));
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
  if (data.ActiveId !== 'saas' || data.Dark !== true) throw new Error('sample/theme switch failed: ' + JSON.stringify({ activeId: data.ActiveId, dark: data.Dark }));
  console.log('sample+theme:', JSON.stringify({ activeId: data.ActiveId, dark: data.Dark, title: await (await page.$('.mp-page-title')).text() }));
  await mp.screenshot({ path: path.join(outDir, 'dark.png') });
}

(async () => {
  let mp;
  try {
    mp = await automator.connect({ wsEndpoint: opts.ws });
    mp.on('console', msg => logs.push(msg));
    mp.on('exception', e => errors.push(e));
    if (opts.scenario === 'awalens') await runAwalens(mp);
    else if (opts.scenario === 'todo') await runTodo(mp);
    else if (opts.scenario === 'notes') await runNotes(mp);
    else if (opts.scenario === 'pigdesk') await runPigdesk(mp);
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
