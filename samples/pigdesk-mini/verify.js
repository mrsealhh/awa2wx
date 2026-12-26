// End-to-end verification for the PigDesk mini-program port (samples/pigdesk-mini).
// Runs the generated page module + compiled C# JS + runtime with a Page()/wx stub and a
// virtual clock, exercising meal approval, menu, bill form, ledger/report, focus/rest timers,
// sleep, pet, settings, receipts and localStorage round-trip.
//   node samples/pigdesk-mini/verify.js [build-output-dir|miniprogram-dir]
'use strict';

const assert = require('assert');
const fs = require('fs');
const path = require('path');

const arg = process.argv[2] || path.join(__dirname, 'dist', 'miniprogram');
const root = path.resolve(arg.endsWith('miniprogram') ? arg : path.join(arg, 'miniprogram'));
const previewDir = path.resolve(root, '..', 'preview');
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');
const exists = rel => fs.existsSync(path.join(root, rel));

// ------------------------------------------------------------------ static checks
const wxml = read('pages/desk/desk.wxml');
const wxss = read('pages/desk/desk.wxss');
const pageJs = read('pages/desk/desk.js');
const csharpJs = read('generated/csharp.js');
const appJson = JSON.parse(read('app.json'));
const pageJson = JSON.parse(read('pages/desk/desk.json'));

assert.ok(appJson.pages.includes('pages/desk/desk'), 'app.json registers pages/desk/desk');
assert.ok(pageJson.navigationBarTitleText.includes('猪事办'), 'page title is 猪事办');
assert.ok(wxml.includes('bindtap="HomeApply"'), 'home apply event bound');
assert.ok(wxml.includes('bindtap="__event" data-evt="OpenReceiptById"'), 'receipt rows dispatch dataset events');
assert.ok(wxml.includes('wx:for="{{__loop_') && wxml.includes('wx:key="Key"'), 'loops lowered and keyed');
assert.ok(wxml.includes('bindinput="OnTaskInput"') && wxml.includes('bindinput="OnBillTitleInput"'), 'input bindings generated');
assert.ok(wxml.includes('scroll-view') && wxml.includes('scroll-y="true"'), 'scroll-view used for scrolling');
assert.ok(!wxml.includes('@on') && !wxml.includes('@(') && !wxml.includes('@foreach'), 'no AwAUI directives leak into WXML');
assert.ok(pageJs.includes('createPage(__component)'), 'page behavior generated from C# component');
assert.ok(csharpJs.includes('class DeskPage') && csharpJs.includes('__view') && csharpJs.includes('__methods'), 'C# component compiled');
assert.ok(csharpJs.includes('__cs.invalidate(this)'), 'background timer loop calls Invalidate()');
assert.ok(csharpJs.includes('__cs.Guid.NewGuid()'), 'Guid support compiled');
assert.ok(wxss.includes('.phone.dark') && wxss.includes('.sheet') && wxss.includes('.keypad'), 'page WXSS copied');
for (const asset of ['emblem.svg', 'desk.svg', 'portrait.svg', 'approved.svg', 'seal.svg', 'sleep-room.svg', 'sleeper.svg', 'Departments/meal.svg', 'Dishes/cover.svg', 'Dishes/stew.svg']) {
  assert.ok(exists(path.join('assets', asset)), 'asset copied: ' + asset);
  assert.ok(fs.existsSync(path.join(previewDir, 'assets', asset)), 'preview asset copied: ' + asset);
}
// every /assets/... reference in WXML must exist in the package
for (const m of wxml.matchAll(/\/assets\/[A-Za-z0-9_./-]+/g)) {
  const rel = m[0].slice(1);
  assert.ok(exists(rel), 'WXML asset reference exists: ' + m[0]);
}
assert.ok(fs.existsSync(path.join(previewDir, 'index.html')), 'browser preview generated');
const capabilityManifest = JSON.parse(read('capabilities.json'));
assert.strictEqual(capabilityManifest.target, 'wechat');
assert.strictEqual(capabilityManifest.capabilities.floatingWindow, false);
assert.strictEqual(capabilityManifest.capabilities.exportImage, true);
assert.strictEqual(capabilityManifest.capabilities.importFile, true);
assert.ok(capabilityManifest.usages.some(u => u.api === 'Wx.ExportCardPng' && u.status === 'mapped'), 'export bridge usage recorded');
assert.ok(capabilityManifest.usages.some(u => u.api === 'Wx.ChooseTextFile' && u.status === 'mapped'), 'file import bridge usage recorded');
assert.ok(capabilityManifest.usages.some(u => u.api === 'Wx.NotifyForeground' && u.status === 'mapped'), 'foreground notify usage recorded');
assert.ok(!csharpJs.includes('SetFloatingPet') && !csharpJs.includes('NotifyBackground'), 'unavailable platform APIs not emitted');
assert.ok(fs.existsSync(path.join(previewDir, 'modules.js')) && fs.existsSync(path.join(previewDir, 'preview.css')), 'preview files generated');
assert.ok(!exists('pages/desk/data.js'), 'no hand-written data module for the C# page');

// ------------------------------------------------------------------ wx / Page stubs + virtual clock
const store = {};
const toasts = [];
let vibrates = 0;
const savedImages = [];
let clipboardText = '';
let nextFileText = '';
let lastSubscribeTemplate = '';
global.wx = {
  setStorage(o) { store[o.key] = o.data; if (o.success) o.success(); if (o.complete) o.complete(); },
  getStorage(o) {
    if (Object.prototype.hasOwnProperty.call(store, o.key)) { if (o.success) o.success({ data: store[o.key] }); }
    else if (o.fail) o.fail({});
    if (o.complete) o.complete();
  },
  removeStorage(o) { delete store[o.key]; if (o.success) o.success(); if (o.complete) o.complete(); },
  showToast(o) { toasts.push(o.title); if (o.complete) o.complete(); },
  vibrateShort(o) { vibrates++; if (o.complete) o.complete(); },
  showLoading(o) { if (o.complete) o.complete(); },
  hideLoading(o) { if (o.complete) o.complete(); },
  setClipboardData(o) { clipboardText = o.data; if (o.success) o.success(); if (o.complete) o.complete(); },
  getClipboardData(o) { if (o.success) o.success({ data: clipboardText }); if (o.complete) o.complete(); },
  chooseMessageFile(o) {
    if (!nextFileText) { if (o.fail) o.fail({ errMsg: 'cancel' }); if (o.complete) o.complete(); return; }
    if (o.success) o.success({ tempFiles: [{ path: 'wxfile://save.txt' }] });
    if (o.complete) o.complete();
  },
  getFileSystemManager() {
    return { readFile(o) { if (o.success) o.success({ data: nextFileText }); if (o.complete) o.complete(); } };
  },
  createOffscreenCanvas(o) {
    const ctx = {
      fillStyle: '', strokeStyle: '', lineWidth: 0, font: '', textAlign: '',
      setLineDash() {}, fillRect() {}, strokeRect() {}, fillText() {}, beginPath() {}, moveTo() {}, lineTo() {}, stroke() {}, arc() {},
    };
    return { width: o.width, height: o.height, getContext() { return ctx; } };
  },
  canvasToTempFilePath(o) { if (o.success) o.success({ tempFilePath: 'wxfile://card.png' }); if (o.complete) o.complete(); },
  saveImageToPhotosAlbum(o) { savedImages.push(o.filePath); if (o.success) o.success(); if (o.complete) o.complete(); },
  requestSubscribeMessage(o) {
    lastSubscribeTemplate = o.tmplIds ? o.tmplIds[0] : '';
    if (o.success) o.success({ [lastSubscribeTemplate]: 'accept' });
    if (o.complete) o.complete();
  },
};

const RealDate = Date;
let virtualNow = new RealDate(2026, 11, 26, 9, 30, 0).getTime(); // 2026-12-26 09:30 local
Date.now = () => virtualNow;
const advance = ms => { virtualNow += ms; };
const setTime = (y, mo, d, h, mi, s) => { virtualNow = new RealDate(y, mo - 1, d, h, mi, s || 0).getTime(); };

let configs = [];
global.Page = cfg => configs.push(cfg);
const pagePath = path.join(root, 'pages', 'desk', 'desk.js');
function loadPage() {
  configs = [];
  delete require.cache[require.resolve(pagePath)];
  delete require.cache[require.resolve(path.join(root, 'generated', 'csharp.js'))];
  delete require.cache[require.resolve(path.join(root, 'runtime', 'awa2wx-runtime.js'))];
  require(pagePath);
  assert.strictEqual(configs.length, 1, 'Page() called once');
  const cfg = configs[0];
  const page = Object.create(cfg);
  page.data = JSON.parse(JSON.stringify(cfg.data || {}));
  page.setData = function (patch) { Object.assign(this.data, patch); };
  return page;
}
const tick = () => new Promise(resolve => setTimeout(resolve, 0));

let page;
const D = () => page.data;
const call = name => page[name]({});
const callAsync = name => page[name]({});
const input = (name, value) => page[name]({ detail: { value } });
const evt = (name, arg) => page.__event({ currentTarget: { dataset: { evt: name, arg0: arg } }, detail: {} });
const num = text => Number(String(text).replace(/[^0-9.-]/g, ''));
const coins = () => num(D().PetCoinsText);
const level = () => num(D().PetLevelLine.replace(/^Lv\./, ''));

async function boot() {
  page = loadPage();
  assert.ok(page.data, 'initial data is available before load');
  page.onLoad({});
  await tick(); await tick();
  page.onHide({}); // stop the 1s UI tick loop; tests advance the virtual clock and call RefreshNow explicitly
}
function reload() {
  page.onUnload({});
  assert.ok(store['pigdesk-mini.v1'] && store['pigdesk-mini.v1'].startsWith('PIGDESK1'), 'storage written on unload');
}

(async () => {
  await boot();

  // ------------------------------------------------------------------ initial state
  assert.strictEqual(D().PhoneClass, 'phone');
  assert.strictEqual(D().HeaderTitle, '猪事办');
  assert.strictEqual(D().IsHomeTab, true);
  assert.strictEqual(D().HasSheet, false);
  assert.strictEqual(D().Tabs.length, 5);
  assert.strictEqual(D().Tabs[0].Css, 'tab active');
  assert.strictEqual(D().MemberName, '小猪同学');
  assert.ok(/^FZ-\d+$/.test(D().MemberNumber), 'member number generated: ' + D().MemberNumber);
  assert.strictEqual(D().MemberJoined, '2026.12.26');
  assert.strictEqual(D().HeaderDate, '12月26日　星期六');
  assert.strictEqual(D().TodayCostText, '¥ 0.00');
  assert.strictEqual(D().ClockText, '25:00');
  assert.strictEqual(D().TimerActive, false);
  assert.strictEqual(D().PetCoinsText, '15 猪币');
  assert.strictEqual(D().PetName, '小猪');
  assert.strictEqual(D().PetLevelLine, 'Lv.1　实习办事员');
  assert.strictEqual(D().PetFullnessText, '55%');
  assert.strictEqual(D().HomeApplyLabel, '申请选餐');
  assert.strictEqual(D().HasEntries, false);
  assert.strictEqual(D().DishItems.length, 12);
  console.log('ok initial state');

  // ------------------------------------------------------------------ menu + meal approval
  call('OpenMenu');
  assert.strictEqual(D().SheetKind, 'menu');
  assert.strictEqual(D().SheetTitle, '我的菜单');
  assert.strictEqual(D().DishItems.length, 12);
  input('OnNewDishInput', '  酸菜鱼  ');
  call('AddDish');
  assert.strictEqual(D().MenuCountText, '共 13 道');
  assert.strictEqual(D().NewDishValue, '');
  assert.ok(D().NoticeText.includes('已添加'), 'add dish hint: ' + D().NoticeText);
  assert.ok(D().DishItems.some(d => d.Name === '酸菜鱼' && d.ImagePath === '/assets/Dishes/cover.svg'), 'custom dish uses cover art');
  input('OnNewDishInput', '酸菜鱼');
  call('AddDish');
  assert.ok(D().SheetError.includes('已经有这道菜'), 'duplicate dish rejected: ' + D().SheetError);
  assert.strictEqual(D().MenuCountText, '共 13 道');
  input('OnNewDishInput', '清蒸鲈鱼');
  call('AddDish');
  assert.strictEqual(D().MenuCountText, '共 14 道');
  assert.strictEqual(D().DishItems[13].Name, '清蒸鲈鱼');
  call('ToggleArrange');
  assert.strictEqual(D().DishItems[0].Removable, true);
  assert.strictEqual(D().ArrangeLabel, '完成');
  call('ToggleArrange'); // keep the menu tidy before drawing
  assert.strictEqual(D().ArrangeLabel, '整理菜单');
  // remove with direct string event
  evt('RemoveDish', '清蒸鲈鱼');
  assert.strictEqual(D().MenuCountText, '共 13 道');
  assert.ok(D().NoticeText.includes('已移除清蒸鲈鱼'));
  evt('RemoveDish', '不存在的菜');
  assert.ok(D().SheetError.includes('找不到'), 'remove missing dish reports error: ' + D().SheetError);
  assert.strictEqual(D().DishItems.length, 13);

  call('MenuDraw');
  assert.strictEqual(D().SheetKind, 'decision');
  assert.strictEqual(D().SheetTitle, '干饭批文');
  assert.ok(D().DecisionDish.length > 0 && D().DishItems.some(d => d.Name === D().DecisionDish), 'drawn dish comes from menu');
  const firstDish = D().DecisionDish;
  assert.ok(D().DecisionFine.includes('批文字号') && D().DecisionFine.includes('2026'), 'decision document text: ' + D().DecisionFine);
  assert.ok(D().DecisionDishImage.startsWith('/assets/Dishes/'), 'decision dish art');
  assert.strictEqual(D().DecisionCanReview, true);
  call('ReviewMeal');
  assert.ok(D().DecisionFoot.includes('已复议 1 次'), 'review count shown: ' + D().DecisionFoot);
  const reviewedDish = D().DecisionDish;
  assert.notStrictEqual(reviewedDish, firstDish, 'review avoids previous dish when avoid-repeats is on');
  call('AcceptMealOnly');
  assert.strictEqual(D().HasSheet, false);
  assert.ok(D().NoticeText.includes('批文已归档'));
  assert.strictEqual(D().HasEntries, true);
  assert.strictEqual(D().RecentRows.length, 1);
  assert.strictEqual(D().RecentRows[0].Title, reviewedDish);
  assert.strictEqual(D().RecentRows[0].Result, '准予开饭');
  assert.strictEqual(D().RecentRows[0].ResultCss, 'chop');
  assert.strictEqual(D().HomeApplyLabel, '申请选餐');
  assert.strictEqual(coins(), 23, '15 + meal reward 3 + first-meal badge bonus 5');
  assert.strictEqual(D().PetBadges[0].Status, '已达成');
  console.log('ok menu + meal approval');

  // ------------------------------------------------------------------ second meal -> linked bill -> ledger
  call('OpenMenu');
  input('OnNewDishInput', '测试菜');
  call('AddDish'); // 14 dishes
  call('MenuDraw');
  assert.ok(D().DecisionDish.length > 0);
  call('AcceptMealAndBill');
  assert.strictEqual(D().SheetKind, 'bill');
  assert.strictEqual(D().SheetTitle, '记一笔');
  assert.strictEqual(D().BillSubmitLabel, '确认入账');
  assert.strictEqual(D().BillDateValue, '2026-12-26');
  assert.strictEqual(D().BillAmountDisplay, '0.00');
  assert.strictEqual(D().BillCategoryOptions.length, 5);
  assert.strictEqual(D().BillTitleValue.length > 0, true, 'meal title carried to bill');
  const linkedTitle = D().BillTitleValue;
  // keypad: valid entry + decimals cap + backspace + clear
  for (const k of ['3', '2', '.', '5', '1']) evt('PressKey', k);
  assert.strictEqual(D().BillAmountDisplay, '32.51');
  evt('PressKey', '1');
  assert.ok(D().SheetError.includes('最多 6 位整数和两位小数'), 'amount decimal limit: ' + D().SheetError);
  assert.strictEqual(D().BillAmountDisplay, '32.51');
  evt('PressKey', 'del');
  assert.strictEqual(D().BillAmountDisplay, '32.5');
  evt('PressKey', 'clear');
  assert.strictEqual(D().BillAmountDisplay, '0.00');
  evt('PressKey', '1'); evt('PressKey', '8'); evt('PressKey', '.'); evt('PressKey', '8');
  assert.strictEqual(D().BillAmountDisplay, '18.8');
  input('OnBillTitleInput', '买苹果');
  evt('SetBillCategory', '购物');
  const shopping = D().BillCategoryOptions.find(c => c.Label === '购物');
  assert.strictEqual(shopping.Css, 'option chosen');
  call('SubmitBill');
  assert.strictEqual(D().SheetKind, 'filed');
  assert.strictEqual(D().SheetTitle, '记账回执');
  assert.strictEqual(D().FiledTitle, '已入账');
  assert.strictEqual(D().FiledAmount, '¥ 18.80');
  assert.strictEqual(D().FiledDetail, '买苹果 · 购物');
  assert.ok(D().FiledNote.includes('分别归档'), 'linked meal note: ' + D().FiledNote);
  assert.strictEqual(D().TodayCostText, '¥ 18.80');
  call('FiledViewLedger');
  assert.strictEqual(D().IsLedgerTab, true);
  assert.strictEqual(D().SheetKind, '');
  assert.strictEqual(D().LedgerBillCount, 1);
  assert.strictEqual(D().LedgerTotalText, '¥ 18.80');
  assert.strictEqual(D().LedgerEmpty, false);
  assert.strictEqual(D().LedgerRows.length, 1);
  assert.strictEqual(D().LedgerRows[0].Title, '买苹果');
  assert.strictEqual(D().LedgerRows[0].ImagePath, '/assets/Departments/ledger.svg');
  assert.strictEqual(D().LedgerRows[0].Result, '¥ 18.80');
  assert.strictEqual(D().LedgerBars.length, 7, 'weekly bars');
  assert.ok(D().LedgerBars.some(b => b.Css === 'bar selected'), 'today bucket selected by default');
  assert.ok(D().SliceViews.length === 5, 'five spending categories');
  assert.strictEqual(D().SliceViews[0].Name, '购物');
  assert.strictEqual(D().SliceViews[0].AmountText, '¥ 18.80');
  assert.strictEqual(D().SliceViews[0].ShareText, '100%');
  assert.strictEqual(D().SliceViews[0].WidthStyle, 'width:100%');
  assert.strictEqual(D().SliceViews[1].ShareText, '0%');
  assert.strictEqual(D().LedgerCanNext, false, 'cannot move past current period');
  // select/deselect bucket
  evt('SelectBucket', 0);
  assert.strictEqual(D().HasBucketFilter, true);
  assert.strictEqual(D().LedgerRows.length, 0, 'other weekday bucket has no bills');
  call('ClearBucket');
  assert.strictEqual(D().LedgerRows.length, 1);
  console.log('ok bill form + ledger chart');

  // ------------------------------------------------------------------ bill validation + backdated bill + edit/delete
  call('BillNewFromLedger');
  assert.strictEqual(D().SheetKind, 'bill');
  assert.strictEqual(D().SheetTitle, '记一笔');
  call('SubmitBill');
  assert.ok(D().SheetError.includes('金额须为'), 'empty amount rejected: ' + D().SheetError);
  // six integer digits allowed, seventh rejected
  for (const k of ['1', '2', '3', '4', '5', '6']) evt('PressKey', k);
  assert.strictEqual(D().BillAmountDisplay, '123456');
  evt('PressKey', '7');
  assert.ok(D().SheetError.includes('最多 6 位整数'), 'integer digits limit: ' + D().SheetError);
  evt('PressKey', 'clear');
  for (const k of ['5']) evt('PressKey', k);
  input('OnBillDateInput', '2026-13-40');
  call('SubmitBill');
  assert.ok(D().SheetError.includes('日期请按'), 'invalid date rejected: ' + D().SheetError);
  input('OnBillDateInput', '2026-12-27');
  call('SubmitBill');
  assert.ok(D().SheetError.includes('日期请按'), 'future date rejected: ' + D().SheetError);
  input('OnBillDateInput', '2026-12-20');
  evt('SetBillCategory', '交通');
  call('SubmitBill');
  assert.strictEqual(D().SheetKind, 'filed');
  assert.strictEqual(D().FiledTitle, '已入账');
  assert.strictEqual(D().FiledDetail, '交通 · 交通', 'empty purpose defaults to category');
  assert.strictEqual(D().FiledAmount, '¥ 5.00');
  assert.strictEqual(D().TodayCostText, '¥ 18.80', 'backdated bill does not count as today cost');
  call('FiledGoHome');
  assert.strictEqual(D().IsHomeTab, true);
  assert.strictEqual(D().RecentRows.length, 3, 'recent list caps at 3 rows');
  // the new backdated bill anchors the ledger on its own week
  call('OpenLedgerTab');
  assert.strictEqual(D().LedgerBillCount, 1);
  assert.strictEqual(D().LedgerRows[0].Title, '交通');
  assert.ok(D().LedgerLabel.includes('12/14') && D().LedgerLabel.includes('12/20'), 'backdated bill week label: ' + D().LedgerLabel);
  assert.strictEqual(D().LedgerCanNext, true);
  call('NextPeriod');
  assert.strictEqual(D().LedgerLabel.includes('12/21'), true);
  assert.strictEqual(D().LedgerBillCount, 1);
  assert.strictEqual(D().LedgerRows[0].Title, '买苹果');
  call('PrevPeriod');
  assert.strictEqual(D().LedgerRows[0].Title, '交通');
  // monthly and yearly views + category shares
  evt('SelectPeriod', 1);
  assert.strictEqual(D().LedgerBillCount, 2);
  assert.strictEqual(D().LedgerTotalText, '¥ 23.80');
  assert.strictEqual(D().LedgerBars.length, 5, 'December 2026 grouped into 5 weekly bars');
  assert.strictEqual(D().SliceViews[0].Name, '购物');
  assert.strictEqual(D().SliceViews[0].ShareText, '79%');
  assert.strictEqual(D().SliceViews[1].Name, '交通');
  assert.ok(D().SliceViews[1].ShareText.includes('21'), 'transport share: ' + D().SliceViews[1].ShareText);
  evt('SelectPeriod', 2);
  assert.strictEqual(D().LedgerBillCount, 2);
  assert.strictEqual(D().LedgerBars.length, 12);
  call('PrevPeriod');
  assert.strictEqual(D().LedgerBillCount, 0, 'previous year empty');
  assert.strictEqual(D().LedgerEmpty, true);
  call('NextPeriod');
  evt('SelectPeriod', 1); // back to month
  // find and edit the backdated bill
  const backRow = D().LedgerRows.find(r => r.Title === '交通');
  assert.ok(backRow, 'backdated bill listed');
  evt('OpenReceiptById', backRow.Id);
  assert.strictEqual(D().SheetKind, 'receipt');
  assert.strictEqual(D().ReceiptIsMeal, false);
  assert.strictEqual(D().ReceiptPaperTitle, '猪事管理局财政管理处');
  assert.strictEqual(D().ReceiptResult, '¥ 5.00');
  assert.strictEqual(D().ReceiptCanEditBill, true);
  assert.strictEqual(D().ReceiptCanMealBill, false);
  assert.strictEqual(D().ReceiptPrimaryKeep, false);
  call('ReceiptOpenEditBill');
  assert.strictEqual(D().SheetKind, 'bill');
  assert.strictEqual(D().SheetTitle, '更正支出');
  assert.strictEqual(D().IsEditingBill, true);
  assert.strictEqual(D().BillAmountDisplay, '5.00');
  assert.strictEqual(D().BillDateValue, '2026-12-20');
  assert.strictEqual(D().BillSubmitLabel, '保存更正');
  evt('PressKey', 'clear');
  evt('PressKey', '6'); evt('PressKey', '.'); evt('PressKey', '6');
  input('OnBillTitleInput', '地铁');
  call('SubmitBill');
  assert.strictEqual(D().SheetKind, 'filed', 'edit bill submit failed: ' + D().SheetError);
  assert.strictEqual(D().FiledAmount, '¥ 6.60');
  assert.strictEqual(D().FiledDetail, '地铁 · 交通');
  call('FiledViewLedger');
  assert.strictEqual(D().LedgerBillCount, 2, 'monthly period stays selected after edit');
  assert.strictEqual(D().LedgerTotalText, '¥ 25.40');
  assert.ok(D().LedgerRows.some(r => r.Title === '地铁' && r.Result === '¥ 6.60'), 'edited bill persisted in ledger');
  // archive filter + delete with confirmation + trail back
  call('OpenArchiveFromHome');
  assert.strictEqual(D().SheetKind, 'archive');
  assert.strictEqual(D().ArchiveRows.length, 4, '2 meals + 2 bills');
  evt('SetArchiveFilter', 'bill');
  assert.strictEqual(D().ArchiveCountText, '共 2 份回执');
  assert.strictEqual(D().ArchiveRows[0].Result, '¥ ••••', 'archive masks bill amounts');
  const billToDelete = D().ArchiveRows.find(r => r.Title === '买苹果');
  evt('OpenReceiptById', billToDelete.Id);
  assert.strictEqual(D().SheetKind, 'receipt');
  assert.strictEqual(D().SheetHasBack, true);
  call('BackSheet');
  assert.strictEqual(D().SheetKind, 'archive');
  evt('OpenReceiptById', billToDelete.Id);
  call('PromptDelete');
  assert.strictEqual(D().SheetKind, 'delete');
  assert.strictEqual(D().SheetTitle, '删除回执');
  call('BackSheet');
  assert.strictEqual(D().SheetKind, 'receipt', 'cancel delete returns to receipt');
  call('PromptDelete');
  call('ConfirmDelete');
  assert.strictEqual(D().SheetKind, '');
  assert.ok(D().NoticeText.includes('回执已删除'));
  call('OpenArchiveFromHome');
  evt('SetArchiveFilter', 'all');
  assert.strictEqual(D().ArchiveRows.length, 3);
  call('CloseSheet');
  console.log('ok validation + edit/delete + archive');

  // ------------------------------------------------------------------ focus timer (pause/resume/complete)
  setTime(2026, 12, 26, 10, 0, 0);
  call('OpenFocusTab');
  assert.strictEqual(D().IsFocusTab, true);
  assert.strictEqual(D().TimerActive, false);
  assert.strictEqual(D().ShowFocusTaskInput, true);
  assert.strictEqual(D().FocusPresets.length, 3);
  evt('SetPreset', 15);
  assert.strictEqual(D().ClockText, '15:00');
  input('OnTaskInput', '写周报');
  call('StartTimer');
  assert.strictEqual(D().TimerActive, true);
  assert.strictEqual(D().TimerCaption, '写周报');
  assert.strictEqual(D().ClockText, '15:00');
  assert.strictEqual(D().TimerPauseLabel, '暂停');
  advance(61 * 1000);
  call('RefreshNow');
  assert.strictEqual(D().ClockText, '13:59', 'ceil remaining after 61s');
  call('PauseTimer');
  assert.strictEqual(D().TimerPaused, true);
  assert.strictEqual(D().TimerPauseLabel, '继续');
  assert.strictEqual(D().ClockText, '13:59');
  advance(30 * 1000);
  call('RefreshNow');
  assert.strictEqual(D().ClockText, '13:59', 'paused timer does not move');
  call('PauseTimer');
  assert.strictEqual(D().TimerPaused, false);
  advance(839 * 1000);
  const beforeFocusCoins = coins();
  call('RefreshNow');
  assert.strictEqual(D().TimerActive, false, 'focus completes when deadline reached');
  assert.strictEqual(D().SheetKind, 'receipt', 'auto-opens receipt on focus tab');
  assert.strictEqual(D().ReceiptIsMeal, false);
  assert.strictEqual(D().ReceiptResult, '15 分钟');
  assert.strictEqual(D().ReceiptNote, '专注已完成，准予休息。');
  assert.strictEqual(D().ReceiptCanEditBill, false);
  assert.strictEqual(D().ReceiptPrimaryKeep, true);
  assert.strictEqual(coins() - beforeFocusCoins, 10, 'focus reward 5 + first-focus badge 5');
  assert.strictEqual(D().PetBadges[1].Status, '已达成');
  assert.ok(D().TodayTimerRows.some(r => r.Title === '写周报' && r.Result === '15 分钟'), 'today timer rows include focus receipt');
  call('ReceiptKeepAction');
  assert.strictEqual(D().SheetKind, '');
  console.log('ok focus timer');

  // abort focus
  setTime(2026, 12, 26, 11, 0, 0);
  evt('SetPreset', 25);
  input('OnTaskInput', '被放弃的任务');
  call('StartTimer');
  advance(10 * 1000);
  call('RefreshNow');
  call('PromptAbort');
  assert.strictEqual(D().SheetKind, 'abort');
  call('ConfirmAbort');
  assert.strictEqual(D().SheetKind, '');
  assert.strictEqual(D().TimerActive, false);
  assert.ok(D().NoticeText.includes('放弃'));
  console.log('ok focus abort');

  // ------------------------------------------------------------------ rest timer (摸鱼工资)
  call('OpenFocusTab');
  evt('SetMode', 'rest');
  assert.strictEqual(D().ShowRateInput, true);
  assert.strictEqual(D().ShowFocusTaskInput, false);
  input('OnRateInput', 'abc');
  call('StartTimer');
  assert.strictEqual(D().TimerActive, false);
  assert.ok(D().NoticeText.includes('时薪须为'), 'invalid hourly rate: ' + D().NoticeText);
  input('OnRateInput', '100.555');
  call('StartTimer');
  assert.strictEqual(D().TimerActive, false, 'more than 2 decimals rejected');
  input('OnRateInput', '100');
  call('StartTimer');
  assert.strictEqual(D().TimerActive, true);
  assert.strictEqual(D().TimerCaption, '摸鱼中');
  assert.strictEqual(D().ShowRateInput, true);
  advance(90 * 1000);
  call('RefreshNow');
  assert.strictEqual(D().ClockText, '01:30');
  assert.strictEqual(D().PayEstimateText, '预计 ¥ 2.50');
  call('PauseTimer');
  assert.strictEqual(D().TimerPaused, true);
  advance(100 * 1000);
  call('RefreshNow');
  assert.strictEqual(D().ClockText, '01:30', 'rest pause does not accumulate');
  assert.strictEqual(D().PayEstimateText, '预计 ¥ 2.50');
  call('PauseTimer');
  advance(30 * 1000);
  call('RefreshNow');
  assert.strictEqual(D().ClockText, '02:00');
  assert.strictEqual(D().PayEstimateText, '预计 ¥ 3.33');
  const beforeRestCoins = coins();
  call('SettleRest');
  assert.strictEqual(D().TimerActive, false);
  assert.strictEqual(D().SheetKind, 'receipt');
  assert.strictEqual(D().ReceiptResult, '02:00');
  assert.ok(D().ReceiptNote.includes('¥ 3.33') && D().ReceiptNote.includes('不计入账本'), 'rest receipt note: ' + D().ReceiptNote);
  assert.strictEqual(coins() - beforeRestCoins, 7, 'rest reward 2 + first-rest badge 5');
  assert.strictEqual(D().PetBadges[3].Status, '已达成');
  call('ReceiptKeepAction');
  // invalid rate edge: negative / > max / empty means 0 (allowed)
  input('OnRateInput', '-1');
  call('StartTimer');
  assert.strictEqual(D().TimerActive, false);
  input('OnRateInput', '1000000');
  call('StartTimer');
  assert.strictEqual(D().TimerActive, false);
  evt('SetMode', 'focus');
  console.log('ok rest timer');

  // ------------------------------------------------------------------ timer persistence across app restart
  setTime(2026, 12, 26, 12, 0, 0);
  evt('SetPreset', 25);
  input('OnTaskInput', '跨重启专注');
  call('StartTimer');
  advance(300 * 1000);
  call('RefreshNow'); // 5 minutes elapsed
  reload();
  advance(60 * 1000); // app closed for another minute
  setTime(2026, 12, 26, 12, 6, 0);
  await boot();
  // restore bookmark: 6 minutes spent of 25 -> 19:00 left
  assert.strictEqual(D().TimerActive, true, 'active focus restored');
  assert.strictEqual(D().TimerCaption, '跨重启专注');
  assert.strictEqual(D().ClockText, '19:00', 'elapsed wall time counted across reload');
  assert.strictEqual(D().IsHomeTab, true);
  assert.strictEqual(D().ClockText, '19:00');
  // let it complete (19 * 60s)
  advance(19 * 60 * 1000);
  call('RefreshNow');
  assert.strictEqual(D().TimerActive, false);
  assert.equal(D().SheetKind, '', 'completed from home tab keeps sheet closed');
  assert.ok(D().NoticeText.includes('专注已完成'));
  assert.strictEqual(D().HasEntries, true);
  console.log('ok timer bookmark persistence');

  // ------------------------------------------------------------------ sleep schedule: nap due / wake / withdraw / makeup validation
  setTime(2026, 12, 26, 23, 10, 0);
  call('OpenSleepSheet');
  assert.strictEqual(D().SheetKind, 'sleep');
  assert.strictEqual(D().SleepingNow, false);
  evt('SetSleepMode', 'nap');
  assert.strictEqual(D().SleepNapNow, true);
  assert.strictEqual(D().SleepModes[1].Css, 'option chosen');
  assert.strictEqual(D().ShowNapChoices, true);
  assert.strictEqual(D().NapOptions.length, 3);
  evt('SetNapMinutes', 10);
  assert.strictEqual(D().SleepBedLabel, '开始午休');
  call('SleepBedAction');
  assert.strictEqual(D().SleepingNow, true);
  assert.strictEqual(D().SleepTitle, '午休已登记');
  assert.ok(D().SleepNote.includes('23:10'), 'pending start note: ' + D().SleepNote);
  assert.ok(D().SleepCountdown.includes('10:00'), 'nap countdown: ' + D().SleepCountdown);
  const beforeSleepVibrates = vibrates;
  advance(10 * 60 * 1000);
  setTime(2026, 12, 26, 23, 20, 0);
  call('RefreshNow');
  assert.ok(D().NoticeText.includes('午休时间到'), 'nap due notice: ' + D().NoticeText);
  assert.ok(vibrates > beforeSleepVibrates, 'vibrate on nap due');
  assert.ok(toasts.some(t => t.includes('午休时间到')), 'foreground toast sent on nap due');
  call('RefreshNow'); // second poll must not re-notify (Notified flag persisted)
  assert.ok(D().NoticeText.includes('午休时间到'));
  setTime(2026, 12, 26, 23, 25, 0);
  call('SleepBedAction'); // opens wake review
  assert.strictEqual(D().SheetKind, 'wake');
  assert.strictEqual(D().SleepStartValue, '2026-12-26 23:10');
  assert.strictEqual(D().SleepEndValue, '2026-12-26 23:25');
  assert.strictEqual(D().SleepWakeButton, '确认并归档');
  input('OnSleepStartInput', '2026-12-26 23:11');
  call('ConfirmWake');
  assert.strictEqual(D().SheetKind, 'receipt');
  assert.strictEqual(D().ReceiptResult, '14 分钟');
  assert.ok(D().ReceiptNote.includes('入睡') && D().ReceiptNote.includes('起床'), 'sleep receipt note: ' + D().ReceiptNote);
  assert.strictEqual(D().ReceiptCanEditSleep, true);
  setTime(2026, 12, 26, 23, 30, 0);
  call('ReceiptOpenEditSleep');
  assert.strictEqual(D().SheetKind, 'wake');
  assert.strictEqual(D().SheetTitle, '更正睡务');
  assert.strictEqual(D().SleepWakeButton, '保存更正');
  input('OnSleepEndInput', '2026-12-26 23:26');
  call('ConfirmWake');
  assert.strictEqual(D().SheetKind, 'receipt');
  assert.strictEqual(D().ReceiptResult, '15 分钟', 'edited sleep duration updated');
  call('ReceiptKeepAction'); // edited receipt closes back to the sleep sheet's origin
  assert.strictEqual(D().SheetKind, '');
  assert.strictEqual(D().HasSleepRows, true);
  assert.strictEqual(D().SleepRows.length, 1);
  // start a nap, then withdraw pending request
  call('OpenSleepSheet');
  assert.strictEqual(D().SheetKind, 'sleep');
  call('SleepBedAction'); // nap mode still active -> start new nap at 23:30
  assert.strictEqual(D().SleepingNow, true);
  call('PromptWithdraw');
  assert.strictEqual(D().SheetKind, 'withdraw');
  call('ConfirmWithdraw');
  assert.strictEqual(D().SheetKind, '');
  assert.strictEqual(D().SleepingNow, false);
  // night sleep + wake cycle at 07:30 next day via makeup
  setTime(2026, 12, 27, 7, 30, 0);
  call('OpenSleepSheet');
  evt('SetSleepMode', 'night');
  assert.strictEqual(D().SleepNapNow, false);
  call('OpenMakeupSleep');
  assert.strictEqual(D().SheetKind, 'wake');
  assert.strictEqual(D().SleepWakeButton, '保存补记');
  assert.strictEqual(D().SleepStartValue, '2026-12-26 23:30');
  assert.strictEqual(D().SleepEndValue, '2026-12-27 07:30');
  input('OnSleepStartInput', 'bad-format');
  call('ConfirmWake');
  assert.ok(D().SheetError.includes('时间格式'), 'bad datetime format: ' + D().SheetError);
  input('OnSleepStartInput', '2026-12-27 08:00');
  call('ConfirmWake');
  assert.ok(D().SheetError.includes('起床时间'), 'end<=start rejected: ' + D().SheetError);
  input('OnSleepStartInput', '2026-12-26 23:20');
  call('ConfirmWake');
  assert.ok(D().SheetError.includes('重叠'), 'overlapping sleep rejected: ' + D().SheetError);
  input('OnSleepStartInput', '2026-12-26 23:30');
  call('ConfirmWake');
  assert.strictEqual(D().SheetKind, 'receipt');
  assert.strictEqual(D().ReceiptResult, '8 小时');
  assert.ok(D().ReceiptNote.includes('23:30') && D().ReceiptNote.includes('07:30'));
  call('ReceiptKeepAction');
  assert.strictEqual(D().SheetKind, '');
  call('OpenSleepSheet');
  assert.strictEqual(D().SleepRows.length, 2);
  call('CloseSheet');
  // pending sleep persists across restart too
  call('OpenSleepSheet');
  evt('SetSleepMode', 'nap');
  call('SleepBedAction');
  assert.strictEqual(D().SleepingNow, true);
  reload();
  setTime(2026, 12, 27, 8, 0, 0);
  await boot();
  call('OpenSleepSheet');
  assert.strictEqual(D().SleepingNow, true, 'pending sleep restored');
  assert.strictEqual(D().SleepTitle, '午休已登记');
  evt('SetSleepMode', 'night'); // locked while pending
  assert.strictEqual(D().SleepNapNow, true, 'mode locked while pending');
  call('PromptWithdraw');
  call('ConfirmWithdraw');
  assert.strictEqual(D().SleepingNow, false);
  console.log('ok sleep rules + persistence');

  // ------------------------------------------------------------------ pet interaction
  setTime(2026, 12, 27, 9, 0, 0);
  call('OpenPetTab');
  assert.strictEqual(D().IsPetTab, true);
  const c0 = coins();
  const patLevel = level();
  call('PatPet');
  assert.strictEqual(D().PetMoodText, '收到摸头申请，准予再摸一次。');
  assert.strictEqual(coins(), c0 + 1, 'first pat of day rewards 1 coin');
  call('PatPet');
  assert.strictEqual(coins(), c0 + 1, 'second pat same day does not reward again');
  call('FeedPet');
  assert.strictEqual(D().PetFullnessText, '30%');
  assert.strictEqual(coins(), c0 + 1 - 3);
  assert.strictEqual(D().PetMoodText, '苹果已签收，果核已归档。');
  call('FeedPet');
  assert.strictEqual(D().PetFullnessText, '60%');
  call('FeedPet');
  assert.strictEqual(D().PetFullnessText, '90%');
  assert.strictEqual(D().PetBadges[4].Status, '已达成', 'feed 3 times badge unlocked (+5 coins)');
  assert.strictEqual(coins(), c0 + 1 - 9 + 5);
  call('FeedPet');
  assert.strictEqual(D().PetFullnessText, '100%');
  assert.strictEqual(level(), 2, 'feeding reaches 80 XP and levels up to Lv.2');
  assert.ok(D().PetLevelLine.includes('Lv.2'));
  assert.ok(D().PetMoodText.includes('升职'), 'level-up gesture text: ' + D().PetMoodText);
  const cFull = coins();
  call('FeedPet');
  assert.ok(D().NoticeText.includes('吃得饱饱'), 'full pet rejects feeding: ' + D().NoticeText);
  assert.strictEqual(coins(), cFull, 'rejected feed does not spend');
  assert.ok(D().PetXpStyle.startsWith('width:') && D().PetXpStyle.endsWith('%'));
  assert.ok(D().PetFullnessStyle === 'width:100%');
  assert.ok(D().PetCoinsText.includes('猪币'));
  // rename pet with validation
  call('OpenPetRenameFromPage');
  assert.strictEqual(D().SheetKind, 'petname');
  assert.strictEqual(D().SheetTitle, '给猪猪改名');
  input('OnNameInput', '超过六个字的猪猪名字');
  call('CommitName');
  assert.ok(D().SheetError.includes('1 至 6 个字'), 'pet name limit: ' + D().SheetError);
  input('OnNameInput', '小福');
  call('CommitName');
  assert.strictEqual(D().SheetKind, '');
  assert.strictEqual(D().PetName, '小福');
  assert.ok(D().NoticeText.includes('名字已更新'));
  call('ToggleReactionTips');
  assert.strictEqual(D().ReactionTipsOn, false);
  // fullness decays 3 points per whole hour
  advance(2 * 60 * 60 * 1000);
  call('RefreshNow');
  assert.strictEqual(D().PetFullnessText, '94%');
  console.log('ok pet + rename + settings');

  // ------------------------------------------------------------------ mine: preferences / pass / rename / bedtime
  call('OpenMine');
  assert.strictEqual(D().IsMineTab, true);
  assert.strictEqual(D().HeaderTitle, '我的');
  assert.strictEqual(D().MemberName, '小猪同学');
  call('ToggleDarkMode');
  assert.strictEqual(D().DarkModeOn, true);
  assert.ok(D().PhoneClass.includes(' dark'), 'dark class applied: ' + D().PhoneClass);
  call('ToggleReduceMotion');
  assert.ok(D().ReduceMotionOn && D().PhoneClass.includes(' reduced'));
  call('ToggleHideAmounts');
  assert.strictEqual(D().HideAmountsOn, true);
  assert.strictEqual(D().TodayCostText, '¥ ••••');
  assert.strictEqual(D().HomeMaskButtonText, '显示金额');
  call('ToggleAvoidRepeats');
  assert.strictEqual(D().AvoidRepeatsOn, false);
  call('ToggleNotifyFocus');
  assert.strictEqual(D().NotifyFocusOn, false);
  call('ToggleNotifyNap');
  assert.strictEqual(D().NotifyNapOn, false);
  assert.strictEqual(D().RemindOn, true);
  call('OpenBedtime');
  assert.strictEqual(D().SheetKind, 'bedtime');
  assert.strictEqual(D().BedTimeValue, '23:00');
  input('OnBedTimeInput', '25:00');
  call('SaveBedtime');
  assert.ok(D().SheetError.includes('HH:mm'), 'bad bedtime rejected: ' + D().SheetError);
  input('OnBedTimeInput', '22:30');
  call('SaveBedtime');
  assert.strictEqual(D().SheetKind, '');
  assert.ok(D().BedtimeLabel.includes('22:30'));
  assert.ok(D().NoticeText.includes('提醒时间已更新'));
  call('ToggleRemind');
  assert.strictEqual(D().RemindOn, false);
  call('ToggleRemind');
  assert.strictEqual(D().RemindOn, true);
  // member rename
  call('OpenRenameMine');
  assert.strictEqual(D().SheetKind, 'rename');
  assert.strictEqual(D().SheetTitle, '修改会员昵称');
  input('OnNameInput', '12345678901');
  call('CommitName');
  assert.ok(D().SheetError.includes('1 至 10 个字'));
  input('OnNameInput', '猪主任');
  call('CommitName');
  assert.strictEqual(D().MemberName, '猪主任');
  assert.ok(D().NoticeText.includes('名字已更新'));
  // pass sheet
  call('OpenPass');
  assert.strictEqual(D().SheetKind, 'pass');
  assert.strictEqual(D().MemberName, '猪主任');
  call('CloseSheet');
  console.log('ok mine preferences + rename');

  // ------------------------------------------------------------------ annual report
  call('OpenAnnual');
  assert.strictEqual(D().SheetKind, 'annual');
  assert.strictEqual(D().AnnualYear, '2026年');
  assert.strictEqual(D().AnnualCanNext, false);
  assert.strictEqual(D().AnnualTitle.length > 0, true);
  assert.strictEqual(D().AnnualMealsText, '2 次');
  assert.strictEqual(D().AnnualFocusText, '40 分钟', '15 min + 25 min focus sessions');
  assert.strictEqual(D().AnnualSpendingText, '¥ ••••', 'annual report follows HideHallAmounts');
  assert.ok(D().AnnualFavoriteText.includes('×1'), 'favorite dish counted: ' + D().AnnualFavoriteText);
  assert.ok(D().AnnualSleepText.length > 0 && D().AnnualSleepText !== '0 分钟', 'sleep duration in report: ' + D().AnnualSleepText);
  call('PrevYear');
  assert.strictEqual(D().AnnualYear, '2025年');
  assert.strictEqual(D().AnnualCanNext, true);
  assert.strictEqual(D().AnnualMealsText, '0 次');
  assert.strictEqual(D().AnnualTitle, '充实的空白年');
  call('NextYear');
  assert.strictEqual(D().AnnualYear, '2026年');
  call('CloseSheet');
  call('ToggleHideAmounts');
  assert.strictEqual(D().HideAmountsOn, false);
  call('OpenAnnual');
  assert.strictEqual(D().AnnualSpendingText, '¥ 6.60');
  call('CloseSheet');
  console.log('ok annual report');

  // ------------------------------------------------------------------ receipt links + archive paging
  // menu paging / receipt meal -> linked bill / archive restore
  call('OpenArchiveFromMine');
  evt('SetArchiveFilter', 'meal');
  assert.strictEqual(D().ArchiveRows.length, 2);
  const mealRow = D().ArchiveRows.find(r => r.Title === linkedTitle);
  assert.ok(mealRow, 'linked meal still archived after its bill was deleted');
  evt('OpenReceiptById', mealRow.Id);
  assert.strictEqual(D().SheetKind, 'receipt');
  assert.strictEqual(D().ReceiptIsMeal, true);
  assert.strictEqual(D().ReceiptPaperTitle, '猪事管理局干饭审批处');
  assert.equal(D().ReceiptCanEditBill, false);
  assert.equal(D().ReceiptCanMealBill, true);
  assert.equal(D().ReceiptMealBillLabel, '去记账', 'bill link is gone after deleting the bill');
  call('BackSheet');
  assert.strictEqual(D().SheetKind, 'archive');
  evt('SetArchiveFilter', 'sleep');
  assert.strictEqual(D().ArchiveRows.length, 2);
  call('CloseSheet');
  // delete the linked meal receipt only, bill remains
  call('OpenMine');
  call('OpenArchiveFromMine');
  evt('SetArchiveFilter', 'all');
  const allBefore = D().ArchiveRows.length;
  assert.ok(allBefore >= 5);
  call('CloseSheet');
  console.log('ok receipt navigation');

  // ------------------------------------------------------------------ persistence round-trip (reload)
  const snapshot = {
    name: D().MemberName, pet: D().PetName, coins: coins(), level: level(),
    dark: D().DarkModeOn, reduced: D().ReduceMotionOn, hide: D().HideAmountsOn,
    avoid: D().AvoidRepeatsOn, notifyFocus: D().NotifyFocusOn, notifyNap: D().NotifyNapOn,
    bedtime: D().BedtimeLabel, menu: D().DishItems.length, sleepRows: D().SleepRows.length,
    todayCost: D().TodayCostText,
  };
  reload();
  await boot();
  assert.strictEqual(D().MemberName, snapshot.name);
  assert.strictEqual(D().PetName, snapshot.pet);
  assert.strictEqual(coins(), snapshot.coins);
  assert.strictEqual(level(), snapshot.level);
  assert.strictEqual(D().DarkModeOn, snapshot.dark);
  assert.strictEqual(D().ReduceMotionOn, snapshot.reduced);
  assert.strictEqual(D().HideAmountsOn, snapshot.hide);
  assert.strictEqual(D().AvoidRepeatsOn, snapshot.avoid);
  assert.strictEqual(D().NotifyFocusOn, snapshot.notifyFocus);
  assert.strictEqual(D().NotifyNapOn, snapshot.notifyNap);
  assert.strictEqual(D().BedtimeLabel, snapshot.bedtime);
  assert.strictEqual(D().DishItems.length, snapshot.menu);
  assert.strictEqual(D().SleepRows.length, snapshot.sleepRows);
  call('OpenArchiveFromHome');
  assert.strictEqual(D().ArchiveRows.length >= 5, true);
  call('CloseSheet');
  call('OpenLedgerTab');
  evt('SelectPeriod', 1);
  assert.strictEqual(D().LedgerTotalText, '¥ 6.60', 'month ledger restored after reload');
  assert.strictEqual(D().TodayCostText, snapshot.todayCost);
  console.log('ok persistence round-trip');

  // ------------------------------------------------------------------ export PNG / save backup / legacy JSON import
  call('OpenMine');
  const imagesBefore = savedImages.length;
  await callAsync('ExportMemberCardAsync');
  assert.strictEqual(savedImages.length, imagesBefore + 1, 'member card PNG saved via offscreen canvas bridge');
  assert.ok(D().NoticeText.includes('会员证图片已保存'), 'member export notice: ' + D().NoticeText);
  call('OpenAnnual');
  await callAsync('ExportAnnualAsync');
  assert.strictEqual(savedImages.length, imagesBefore + 2, 'annual report PNG saved');
  assert.ok(D().NoticeText.includes('年度报告图片已保存'));
  call('CloseSheet');
  call('OpenMine');
  call('OpenArchiveFromMine');
  assert.ok(D().ArchiveRows.length > 0);
  evt('OpenReceiptById', D().ArchiveRows[0].Id);
  const imagesBeforeReceipt = savedImages.length;
  await callAsync('ExportReceiptAsync');
  assert.strictEqual(savedImages.length, imagesBeforeReceipt + 1, 'receipt PNG saved');
  assert.ok(D().NoticeText.includes('回执图片已保存'));
  call('CloseSheet');

  // clipboard backup + restore
  call('OpenMine');
  await callAsync('ExportSaveClipboardAsync');
  assert.ok(clipboardText.startsWith('PIGDESK1'), 'save text copied to clipboard');
  const restoredName = D().MemberName;
  call('OpenRenameMine');
  input('OnNameInput', '临时改名');
  call('CommitName');
  assert.strictEqual(D().MemberName, '临时改名');
  await callAsync('ImportFromClipboardAsync');
  assert.strictEqual(D().MemberName, restoredName, 'clipboard import restored member name');
  assert.ok(D().NoticeText.includes('存档已导入'), 'import notice: ' + D().NoticeText);

  // file import of a PIGDESK1 backup
  nextFileText = clipboardText;
  call('OpenRenameMine');
  input('OnNameInput', '临时文件改名');
  call('CommitName');
  assert.strictEqual(D().MemberName, '临时文件改名');
  await callAsync('ImportFromFileAsync');
  assert.strictEqual(D().MemberName, restoredName, 'file import restored backup');

  // invalid save text
  nextFileText = 'not a valid save';
  await callAsync('ImportFromFileAsync');
  assert.ok(D().NoticeText.includes('无法导入'), 'invalid save rejected: ' + D().NoticeText);

  // legacy desktop/Android prototype.json migration
  const legacy = {
    Name: '旧档会员', Joined: '2024-05-01T00:00:00', Number: 'FZ-123456',
    Menu: ['红烧肉', '米饭'],
    Entries: [
      { Type: 2, Title: '旧账单', When: '2024-06-01T12:30:00', Cost: 12.5, Minutes: 0, Category: '餐饮', Seconds: 0, EstimatedPay: 0, IsNap: false, MealId: null, Id: '11111111-1111-1111-1111-111111111111' },
      { Type: 0, Title: '红烧肉', When: '2024-06-01T12:00:00', Cost: 0, Minutes: 0, Category: '', Seconds: 0, EstimatedPay: 0, IsNap: false, MealId: null, Id: '22222222-2222-2222-2222-222222222222' },
    ],
    Sleep: { Remind: true, Notify: true, Reminder: '22:30:00', NextReminder: null, NapMinutes: 30, Pending: null },
    Pig: { Name: '旧猪', Stamps: [{ Day: '2024-06-01', Task: 0 }], Imported: true, FeedCount: 2, FoodAfterMeal: 70, LastMeal: '2024-06-01T13:00:00' },
    HourlyRate: 50, Minutes: 30, AvoidRepeats: false, HideHallAmounts: true, NotifyFocus: false,
    CloseToTray: false, ReduceMotion: true, DarkMode: true, ActiveTimer: null,
  };
  nextFileText = JSON.stringify(legacy);
  await callAsync('ImportFromFileAsync');
  assert.strictEqual(D().MemberName, '旧档会员');
  assert.strictEqual(D().MemberNumber, 'FZ-123456');
  assert.strictEqual(D().MemberJoined, '2024.05.01');
  assert.strictEqual(D().PetName, '旧猪');
  assert.strictEqual(D().HideAmountsOn, true);
  assert.strictEqual(D().DarkModeOn, true);
  assert.strictEqual(D().ReduceMotionOn, true);
  assert.strictEqual(D().AvoidRepeatsOn, false);
  assert.strictEqual(D().NotifyFocusOn, false);
  assert.ok(D().BedtimeLabel.includes('22:30'), 'legacy reminder time migrated: ' + D().BedtimeLabel);
  assert.strictEqual(D().DishItems.length, 2);
  assert.ok(D().NoticeText.includes('存档已导入'));
  call('OpenArchiveFromHome');
  assert.strictEqual(D().ArchiveRows.length, 2, 'legacy entries migrated');
  assert.strictEqual(D().ArchiveRows[0].Title, '旧账单');
  call('CloseSheet');
  nextFileText = '';
  console.log('ok export PNG + save migration + legacy JSON');

  // ------------------------------------------------------------------ corrupt storage falls back safely
  store['pigdesk-mini.v1'] = 'PIGDESK1\nE|bad-guid|0|x|2026-01-01 00:00:00|1|0|餐饮|0|0|0|';
  await boot();
  assert.strictEqual(D().IsHomeTab, true);
  assert.ok(D().NoticeText.includes('存档读取失败'), 'invalid save reports fallback: ' + D().NoticeText);
  assert.ok(Array.isArray(D().Tabs) && D().Tabs.length === 5);
  call('OpenMenu');
  assert.ok(D().DishItems.length >= 1, 'menu remains usable after corrupt save');
  call('CloseSheet');
  store['pigdesk-mini.v1'] = 'garbage';
  await boot();
  assert.strictEqual(D().IsHomeTab, true);
  assert.strictEqual(D().Tabs.length, 5);
  console.log('ok corrupt storage fallback');

  page.onUnload({});
  console.log('OK pigdesk-mini verify.js: PigDesk port (meals, bills, ledger, charts, timers, sleep, pet, mine, persistence) passed');
  console.log('  ' + JSON.stringify({
    packageBytes: fs.readdirSync(root).length + ' entries',
    entries: snapshot.menu,
    coins: snapshot.coins,
    level: snapshot.level,
    storageBytes: store['pigdesk-mini.v1'] ? store['pigdesk-mini.v1'].length : 0,
  }));
  process.exit(0);
})().catch(err => {
  console.error(err);
  process.exit(1);
});
