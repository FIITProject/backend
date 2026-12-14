// Светлая или тёмная тема. Пока преподаватель не выбрал сам — как в системе; выбор хранится в этом браузере.
// До первой отрисовки тему ставит скрипт в index.html (без вспышки светлой страницы), дальше — этот модуль.

export type Theme = 'light' | 'dark';

const KEY = 'fiit-hometask:theme';
const media = () => window.matchMedia('(prefers-color-scheme: dark)');

function saved(): Theme | null {
  try {
    const v = localStorage.getItem(KEY);
    return v === 'light' || v === 'dark' ? v : null;
  } catch {
    return null;
  }
}

export const currentTheme = (): Theme => saved() ?? (media().matches ? 'dark' : 'light');

const apply = () => { document.documentElement.dataset.theme = currentTheme(); };

export function setTheme(theme: Theme) {
  try { localStorage.setItem(KEY, theme); } catch { /* только до перезагрузки */ }
  document.documentElement.dataset.theme = theme;
  listeners.forEach(l => l());
}

const listeners = new Set<() => void>();

/** Подписка на смену темы (кнопкой или в системе, если выбора нет). Возвращает отписку. */
export function onThemeChange(listener: () => void): () => void {
  listeners.add(listener);
  return () => { listeners.delete(listener); };
}

// Система переключилась (например, ночью) — следуем ей, если преподаватель не выбрал тему сам
media().addEventListener('change', () => {
  if (saved()) return;
  apply();
  listeners.forEach(l => l());
});
