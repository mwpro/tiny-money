// tinymoney Wrapped — one-off yearly summary for the family.
// Reads the tinymoney database (read-only), computes stats in JS and writes:
//   out/data.json    – computed stats (inspect / tweak before publishing)
//   out/transactions.csv – raw transactions (this year + previous) for finding curiosities
//   out/wrapped.html – template.html with the stats embedded (publish as a Claude artifact)
//
// Usage:
//   node wrapped.mjs --conn "Server=localhost;Database=tinymoney;User ID=root;Password=...;"
//   node wrapped.mjs --secrets C:\path\appsettings.secret.json --year 2026 --title "Rodzina K."
//   node wrapped.mjs --from-json out/data.json          (re-render HTML only, e.g. after editing texts)
// Options:
//   --year 2026                     year to summarise (default: current year)
//   --exclude-categories "A,B"      category names left out of spending (e.g. own transfers, savings)
//   --exclude-subcategories "A,B"   same for subcategories
//   --title "..."                   name shown on the first card
//   --demo                          mark the output as sample data
// Extra slides: out/extras.json (see CIEKAWOSTKI.md) is merged in on every render.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const args = parseArgs(process.argv.slice(2));
const outDir = path.join(here, 'out');
fs.mkdirSync(outDir, { recursive: true });

let data;
if (args['from-json']) {
  data = JSON.parse(fs.readFileSync(args['from-json'], 'utf8'));
} else {
  const year = Number(args.year ?? new Date().getFullYear());
  const raw = await loadRaw(connectionOptions(args), year);
  data = computeStats(raw, {
    year,
    title: args.title ?? '',
    excludeCategories: list(args['exclude-categories']),
    excludeSubcategories: list(args['exclude-subcategories']),
  });
  if (args.demo) data.demo = true;
  writeCsv(path.join(outDir, 'transactions.csv'), raw.transactions, raw.tags);
  fs.writeFileSync(path.join(outDir, 'data.json'), JSON.stringify(data, null, 2));
  console.log(`Wrote ${path.join(outDir, 'data.json')}`);
}
const extrasPath = path.join(outDir, 'extras.json');
if (fs.existsSync(extrasPath)) {
  data = { ...data, extras: JSON.parse(fs.readFileSync(extrasPath, 'utf8')) };
  console.log(`Merged ${data.extras.length} extra slide(s) from ${extrasPath}`);
}
const template = fs.readFileSync(path.join(here, 'template.html'), 'utf8');
const html = template.replace(
  /<script id="data" type="application\/json">[\s\S]*?<\/script>/,
  () => `<script id="data" type="application/json">${JSON.stringify(data).replace(/</g, '\\u003c')}</script>`,
);
fs.writeFileSync(path.join(outDir, 'wrapped.html'), html);
console.log(`Wrote ${path.join(outDir, 'wrapped.html')}`);

// ---------------------------------------------------------------- helpers

// All verified transactions of the year and the year before, one per line, for ad-hoc exploration.
function writeCsv(file, txs, tags) {
  const byTx = new Map();
  for (const t of tags) byTx.set(t.txId, [...(byTx.get(t.txId) ?? []), t.tag]);
  const cell = (v) => (v == null ? '' : /[",\n;]/.test(String(v)) ? `"${String(v).replace(/"/g, '""')}"` : String(v));
  const cols = ['id', 'date', 'amount', 'isExpense', 'vendor', 'cat', 'sub', 'description', 'tags'];
  const lines = txs.map((t) => cols.map((c) => cell(c === 'tags' ? (byTx.get(t.id) ?? []).join('|') : c === 'isExpense' ? Number(t.isExpense) : t[c])).join(','));
  fs.writeFileSync(file, [cols.join(','), ...lines].join('\n'));
  console.log(`Wrote ${file} (${txs.length} rows)`);
}

function parseArgs(argv) {
  const o = {};
  for (let i = 0; i < argv.length; i++) {
    if (!argv[i].startsWith('--')) continue;
    const k = argv[i].slice(2);
    o[k] = argv[i + 1] && !argv[i + 1].startsWith('--') ? argv[++i] : true;
  }
  return o;
}
function list(s) {
  return typeof s === 'string' ? s.split(',').map((x) => x.trim().toLowerCase()).filter(Boolean) : [];
}

// Accepts an ADO.NET-style connection string (as in appsettings ConnectionStrings:TransactionsDb).
function connectionOptions(a) {
  let cs = a.conn ?? process.env.TINYMONEY_DB;
  const secrets = a.secrets ?? (fs.existsSync('/run/secrets/appsettings.secret.json') ? '/run/secrets/appsettings.secret.json' : null);
  if (!cs && secrets) cs = JSON.parse(fs.readFileSync(secrets, 'utf8').replace(/^\uFEFF/, '')).ConnectionStrings?.TransactionsDb;
  if (!cs) throw new Error('No connection string: pass --conn, --secrets or set TINYMONEY_DB');
  const kv = Object.fromEntries(
    cs.split(';').filter((p) => p.includes('=')).map((p) => {
      const i = p.indexOf('=');
      return [p.slice(0, i).trim().toLowerCase().replace(/\s+/g, ''), p.slice(i + 1).trim()];
    }),
  );
  return {
    host: kv.server ?? kv.host ?? kv.datasource ?? 'localhost',
    port: Number(kv.port ?? 3306),
    database: kv.database ?? kv.initialcatalog,
    user: kv.userid ?? kv.uid ?? kv.user ?? kv.username,
    password: kv.password ?? kv.pwd,
    charset: 'utf8mb4',
    dateStrings: true,
    decimalNumbers: true,
  };
}

async function loadRaw(opts, year) {
  const mysql = await import('mysql2/promise');
  const db = await mysql.createConnection(opts);
  const q = async (sql, p = []) => (await db.query(sql, p))[0];
  const from = `${year - 1}-01-01`, to = `${year}-12-31`;
  try {
    return {
      transactions: await q(
        `SELECT t.id, t.amount, CAST(t.is_expense AS UNSIGNED) AS isExpense, t.transaction_date AS date, t.description,
                t.vendor_id AS vendorId, v.name AS vendor,
                s.id AS subId, s.name AS sub, c.id AS catId, c.name AS cat
           FROM \`transaction\` t
           LEFT JOIN vendor v ON v.id = t.vendor_id
           LEFT JOIN subcategory s ON s.id = t.subcategory_id
           LEFT JOIN category c ON c.id = s.parent_category_id
          WHERE t.is_verified = 1 AND t.transaction_date BETWEEN ? AND ?`, [from, to]),
      // first transaction ever per vendor, to find vendors discovered this year
      vendorFirstSeen: await q(
        `SELECT vendor_id AS vendorId, MIN(transaction_date) AS firstDate
           FROM \`transaction\` WHERE vendor_id IS NOT NULL AND is_verified = 1 GROUP BY vendor_id`),
      tags: await q(
        `SELECT tt.transaction_id AS txId, tg.name AS tag
           FROM transaction_tag tt JOIN tag tg ON tg.id = tt.tag_id
           JOIN \`transaction\` t ON t.id = tt.transaction_id
          WHERE t.transaction_date BETWEEN ? AND ?`, [from, to]),
      budgets: await q(
        `SELECT b.year, b.month, b.amount, b.subcategory_id AS subId, s.name AS sub
           FROM budget b JOIN subcategory s ON s.id = b.subcategory_id WHERE b.year = ?`, [year]),
      ai: await safe(() => q(
        `SELECT COUNT(*) AS total, SUM(vendor_correct = 1) AS vendorOk, SUM(subcategory_correct = 1) AS subOk,
                SUM(verified_at IS NOT NULL) AS verified
           FROM transaction_ai_suggestion WHERE YEAR(created_at) = ?`, [year])),
    };
  } finally {
    await db.end();
  }
}
async function safe(fn) {
  try { return await fn(); } catch (e) { console.warn('skipped:', e.message); return []; }
}

// ---------------------------------------------------------------- stats

export function computeStats(raw, cfg) {
  const { year } = cfg;
  const r2 = (x) => Math.round(x * 100) / 100;
  const sum = (a, f = (x) => x.amount) => r2(a.reduce((s, x) => s + f(x), 0));
  const excluded = (t) =>
    cfg.excludeCategories.includes((t.cat ?? '').toLowerCase()) ||
    cfg.excludeSubcategories.includes((t.sub ?? '').toLowerCase());
  const all = raw.transactions.map((t) => ({ ...t, amount: Number(t.amount), isExpense: !!Number(t.isExpense), y: +t.date.slice(0, 4), m: +t.date.slice(5, 7) }));
  const cur = all.filter((t) => t.y === year && !excluded(t));
  const prev = all.filter((t) => t.y === year - 1 && !excluded(t));
  const exp = cur.filter((t) => t.isExpense), inc = cur.filter((t) => !t.isExpense);
  const pexp = prev.filter((t) => t.isExpense), pinc = prev.filter((t) => !t.isExpense);
  const lastDate = cur.reduce((d, t) => (t.date > d ? t.date : d), `${year}-01-01`);
  // compare with the same part of the previous year when the year isn't over yet
  const cut = `${year - 1}${lastDate.slice(4)}`;
  const pexpYtd = pexp.filter((t) => t.date <= cut);

  const group = (arr, key) => {
    const m = new Map();
    for (const t of arr) {
      const k = key(t);
      if (k == null) continue;
      const g = m.get(k) ?? { name: k, amount: 0, count: 0, months: new Set(), items: [] };
      g.amount += t.amount; g.count++; g.months.add(t.m); g.items.push(t);
      m.set(k, g);
    }
    return [...m.values()].map((g) => ({ ...g, amount: r2(g.amount) })).sort((a, b) => b.amount - a.amount);
  };

  const expTotal = sum(exp), incTotal = sum(inc);
  const days = Math.round((Date.parse(lastDate) - Date.parse(`${year}-01-01`)) / 864e5) + 1;

  // months
  const months = Array.from({ length: 12 }, (_, i) => ({
    m: i + 1,
    expenses: sum(exp.filter((t) => t.m === i + 1)),
    income: sum(inc.filter((t) => t.m === i + 1)),
    count: cur.filter((t) => t.m === i + 1).length,
  }));
  const activeMonths = months.filter((x) => x.count > 0);
  const byExp = [...activeMonths].sort((a, b) => b.expenses - a.expenses);

  // categories
  const cats = group(exp, (t) => t.cat ?? 'Bez kategorii');
  const pcats = new Map(group(pexpYtd, (t) => t.cat ?? 'Bez kategorii').map((c) => [c.name, c.amount]));
  const categories = cats.map((c) => ({
    name: c.name, amount: c.amount, count: c.count, share: r2((c.amount / expTotal) * 100),
    prevAmount: pcats.get(c.name) ?? 0,
    topSub: group(c.items, (t) => t.sub)[0]?.name ?? null,
  }));
  const subs = group(exp, (t) => t.sub);
  const psubs = new Map(group(pexpYtd, (t) => t.sub).map((s) => [s.name, s.amount]));
  const changes = subs
    .map((s) => ({ name: s.name, amount: s.amount, prevAmount: psubs.get(s.name) ?? 0 }))
    .concat([...psubs].filter(([n]) => !subs.some((s) => s.name === n)).map(([name, prevAmount]) => ({ name, amount: 0, prevAmount })))
    .map((s) => ({ ...s, diff: r2(s.amount - s.prevAmount) }))
    .filter((s) => Math.max(s.amount, s.prevAmount) >= 300);
  const growth = [...changes].sort((a, b) => b.diff - a.diff).slice(0, 3).filter((s) => s.diff > 0);
  const decline = [...changes].sort((a, b) => a.diff - b.diff).slice(0, 3).filter((s) => s.diff < 0);

  // vendors
  const vendors = group(exp, (t) => t.vendor);
  const vend = (v) => ({ name: v.name, amount: v.amount, count: v.count, months: v.months.size, avg: r2(v.amount / v.count) });
  const topVendorsByAmount = vendors.slice(0, 5).map(vend);
  const topVendorsByCount = [...vendors].sort((a, b) => b.count - a.count || b.amount - a.amount).slice(0, 5).map(vend);
  const loyal = [...vendors].sort((a, b) => b.months.size - a.months.size || b.count - a.count).slice(0, 1).map(vend)[0] ?? null;
  const firstSeen = new Map(raw.vendorFirstSeen.map((v) => [v.vendorId, v.firstDate]));
  const newVendors = vendors.filter((v) => (firstSeen.get(v.items[0].vendorId) ?? '').startsWith(String(year))).map(vend);

  // biggest expenses
  const describe = (t) => ({ date: t.date, amount: t.amount, vendor: t.vendor, description: t.description, sub: t.sub, cat: t.cat });
  const biggest = [...exp].sort((a, b) => b.amount - a.amount).slice(0, 5).map(describe);

  // days
  const daily = new Map();
  for (const t of exp) {
    const d = daily.get(t.date) ?? { amount: 0, count: 0 };
    d.amount += t.amount; d.count++; daily.set(t.date, d);
  }
  const calendar = [];
  let streak = 0, bestStreak = 0, bestStreakEnd = null, noSpendDays = 0;
  for (let i = 0; i < days; i++) {
    const d = new Date(Date.UTC(year, 0, 1 + i)).toISOString().slice(0, 10);
    const v = daily.get(d);
    calendar.push(v ? r2(v.amount) : 0);
    if (!v) { noSpendDays++; streak++; if (streak > bestStreak) { bestStreak = streak; bestStreakEnd = d; } } else streak = 0;
  }
  const dayList = [...daily].map(([date, v]) => ({ date, amount: r2(v.amount), count: v.count }));
  const busiestDay = [...dayList].sort((a, b) => b.count - a.count || b.amount - a.amount)[0] ?? null;
  const priciestDay = [...dayList].sort((a, b) => b.amount - a.amount)[0] ?? null;
  const weekdays = Array.from({ length: 7 }, (_, i) => ({ d: i, amount: 0, count: 0 })); // 0 = Monday
  for (const t of exp) {
    const w = (new Date(t.date + 'T00:00:00Z').getUTCDay() + 6) % 7;
    weekdays[w].amount += t.amount; weekdays[w].count++;
  }
  weekdays.forEach((w) => (w.amount = r2(w.amount)));

  // small purchases
  const SMALL = 30;
  const small = exp.filter((t) => t.amount < SMALL);
  const smallTopVendor = group(small, (t) => t.vendor)[0];

  // tags
  const tagMap = new Map();
  for (const tg of raw.tags) (tagMap.get(tg.txId) ?? tagMap.set(tg.txId, []).get(tg.txId)).push(tg.tag);
  const tagged = cur.filter((t) => tagMap.has(t.id)).flatMap((t) => tagMap.get(t.id).map((tag) => ({ ...t, tag })));
  const tags = group(tagged.filter((t) => t.isExpense), (t) => t.tag).slice(0, 5).map((g) => {
    const ds = g.items.map((t) => t.date).sort();
    return { name: g.name, amount: g.amount, count: g.count, from: ds[0], to: ds.at(-1) };
  });

  // budgets: total planned vs actual on budgeted subcategories, per month
  let budget = null;
  if (raw.budgets.length) {
    const bm = Array.from({ length: 12 }, (_, i) => {
      const b = raw.budgets.filter((x) => x.month === i + 1);
      const ids = new Set(b.map((x) => x.subId));
      return {
        m: i + 1,
        planned: sum(b, (x) => Number(x.amount)),
        actual: sum(exp.filter((t) => t.m === i + 1 && ids.has(t.subId))),
      };
    }).filter((x) => x.planned > 0 && months[x.m - 1].count > 0);
    const over = new Map();
    for (const b of raw.budgets) {
      const actual = sum(exp.filter((t) => t.m === b.month && t.subId === b.subId));
      if (actual > Number(b.amount) && months[b.month - 1].count > 0) over.set(b.sub, (over.get(b.sub) ?? 0) + 1);
    }
    const worst = [...over].sort((a, b) => b[1] - a[1])[0];
    budget = {
      months: bm,
      monthsWithin: bm.filter((x) => x.actual <= x.planned).length,
      mostOftenOver: worst ? { name: worst[0], months: worst[1] } : null,
    };
  }

  const ai = raw.ai?.[0] && Number(raw.ai[0].total) > 0
    ? { total: Number(raw.ai[0].total), verified: Number(raw.ai[0].verified), vendorOk: Number(raw.ai[0].vendorOk), subOk: Number(raw.ai[0].subOk) }
    : null;

  return {
    generatedAt: new Date().toISOString(),
    year, title: cfg.title, lastDate, days,
    excluded: { categories: cfg.excludeCategories, subcategories: cfg.excludeSubcategories },
    totals: {
      transactions: cur.length, expenses: expTotal, income: incTotal, net: r2(incTotal - expTotal),
      expenseCount: exp.length, incomeCount: inc.length, perDay: r2(expTotal / days),
      avgExpense: exp.length ? r2(expTotal / exp.length) : 0,
    },
    previous: {
      expenses: sum(pexp), income: sum(pinc), transactions: prev.length,
      expensesSamePeriod: sum(pexpYtd), cutoff: cut,
    },
    months,
    priciestMonth: byExp[0] ?? null,
    cheapestMonth: byExp.at(-1) ?? null,
    categories, growth, decline,
    topVendorsByAmount, topVendorsByCount, loyalVendor: loyal,
    vendorCount: vendors.length,
    newVendors: { count: newVendors.length, top: newVendors.slice(0, 5) },
    biggest,
    calendar, noSpendDays, longestNoSpendStreak: { days: bestStreak, end: bestStreakEnd },
    busiestDay, priciestDay, weekdays,
    small: { limit: SMALL, count: small.length, amount: sum(small), topVendor: smallTopVendor ? { name: smallTopVendor.name, count: smallTopVendor.count, amount: smallTopVendor.amount } : null },
    tags, budget, ai,
    // Free texts shown on cards; fill in by hand or ask Claude, then re-render with --from-json.
    texts: { intro: '', outro: '' },
  };
}
