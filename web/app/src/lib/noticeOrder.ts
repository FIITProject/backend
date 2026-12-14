// Порядок уведомлений колокольчика: новые сверху.
// Уведомления — сводные счётчики («просрочено сдач — 3») без своего времени, поэтому время появления
// запоминаем в браузере: уведомление появилось или его счётчик вырос — оно новое и поднимается наверх.

export interface Notice { key: string; count: number; to: string; text: string }

const STORE_KEY = 'fiit.notices.seen';

type Seen = Record<string, { count: number; at: number }>;

function load(): Seen {
  try {
    const raw = localStorage.getItem(STORE_KEY);
    return raw ? (JSON.parse(raw) as Seen) : {};
  } catch {
    return {};
  }
}

/** Сортирует уведомления от новых к старым и обновляет запомненные времена. Одновременные сохраняют исходный порядок. */
export function orderNotices(notices: Notice[], now = Date.now()): Notice[] {
  const prev = load();
  const next: Seen = {};
  for (const n of notices) {
    const p = prev[n.key];
    next[n.key] = p && n.count <= p.count ? { count: n.count, at: p.at } : { count: n.count, at: now };
  }
  try {
    localStorage.setItem(STORE_KEY, JSON.stringify(next));
  } catch { /* без сохранения порядок — как пришли */ }
  return notices
    .map((n, i) => ({ n, i }))
    .sort((a, b) => next[b.n.key].at - next[a.n.key].at || a.i - b.i)
    .map(x => x.n);
}
