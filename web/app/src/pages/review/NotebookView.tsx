import { Fragment, type ReactNode } from 'react';

/**
 * Ноутбук Jupyter (.ipynb) только для чтения — на странице проверки вместо PDF.
 * Безопасность: ничего из ноутбука не вставляется как HTML. Markdown разбирается сюда же в React-элементы
 * (сырой HTML остаётся текстом), выводы text/html и javascript не показываются, картинки — только PNG/JPEG/GIF из base64 внутри файла,
 * ссылки — только http(s) и mailto; внешние картинки не грузятся (не светим адрес преподавателя).
 */

type Source = string | string[] | undefined;
type MimeBundle = Record<string, Source>;

interface Output {
  output_type?: string;
  name?: string;
  text?: Source;
  data?: MimeBundle;
  ename?: string;
  evalue?: string;
  traceback?: string[];
}

interface Cell {
  cell_type?: string;
  source?: Source;
  execution_count?: number | null;
  outputs?: Output[];
  attachments?: Record<string, MimeBundle>;
}

export interface Notebook {
  cells: Cell[];
  language: string;
}

const MAX_TEXT = 20_000;
const IMAGE_TYPES = ['image/png', 'image/jpeg', 'image/gif'];
const BASE64 = /^[A-Za-z0-9+/=\s]+$/;

/** Разбор файла; бросает Error с понятным текстом. */
export function parseNotebook(text: string): Notebook {
  let raw: unknown;
  try {
    raw = JSON.parse(text);
  } catch {
    throw new Error('файл не разбирается как JSON');
  }
  const nb = raw as { cells?: unknown; metadata?: { kernelspec?: { language?: unknown }; language_info?: { name?: unknown } } };
  if (!nb || typeof nb !== 'object' || !Array.isArray(nb.cells)) throw new Error('в файле нет ячеек');
  const lang = nb.metadata?.language_info?.name ?? nb.metadata?.kernelspec?.language;
  return { cells: nb.cells.filter((c): c is Cell => !!c && typeof c === 'object'), language: typeof lang === 'string' ? lang : 'python' };
}

const join = (s: Source): string => (Array.isArray(s) ? s.filter(x => typeof x === 'string').join('') : typeof s === 'string' ? s : '');
// eslint-disable-next-line no-control-regex
const stripAnsi = (s: string) => s.replace(/\x1b\[[0-9;]*[A-Za-z]/g, '');

function clip(s: string) {
  return s.length > MAX_TEXT ? `${s.slice(0, MAX_TEXT)}\n… (вывод обрезан, полностью — в скачанном файле)` : s;
}

function imageOf(bundle: MimeBundle | undefined, alt: string): ReactNode {
  for (const type of IMAGE_TYPES) {
    const b64 = join(bundle?.[type]);
    if (b64 && BASE64.test(b64)) return <img alt={alt} className="nb-image" src={`data:${type};base64,${b64.replace(/\s/g, '')}`} />;
  }
  return null;
}

export function NotebookView({ notebook }: { notebook: Notebook }) {
  if (notebook.cells.length === 0) return <div className="text-muted">Ноутбук пустой</div>;
  return (
    <div className="nb">
      {notebook.cells.map((cell, i) => (
        <CellView cell={cell} key={i} language={notebook.language} />
      ))}
    </div>
  );
}

function CellView({ cell, language }: { cell: Cell; language: string }) {
  const source = join(cell.source);
  if (cell.cell_type === 'markdown') {
    return <div className="nb-cell nb-markdown"><Markdown attachments={cell.attachments} text={source} /></div>;
  }
  if (cell.cell_type === 'raw') {
    return <div className="nb-cell"><pre className="nb-pre nb-raw">{clip(source)}</pre></div>;
  }
  const outputs = cell.outputs ?? [];
  return (
    <div className="nb-cell nb-code">
      <div className="nb-prompt" title={language}>[{cell.execution_count ?? ' '}]</div>
      <div className="nb-body">
        <pre className="nb-pre nb-source">{clip(source) || ' '}</pre>
        {outputs.map((o, i) => <OutputView key={i} output={o} />)}
      </div>
    </div>
  );
}

function OutputView({ output }: { output: Output }) {
  switch (output.output_type) {
    case 'stream':
      return <pre className={`nb-pre nb-output${output.name === 'stderr' ? ' nb-output--stderr' : ''}`}>{clip(stripAnsi(join(output.text)))}</pre>;
    case 'error':
      return (
        <pre className="nb-pre nb-output nb-output--error">
          {clip(stripAnsi(output.traceback?.length ? output.traceback.join('\n') : `${output.ename ?? 'Error'}: ${output.evalue ?? ''}`))}
        </pre>
      );
    case 'execute_result':
    case 'display_data': {
      const data = output.data ?? {};
      const image = imageOf(data, 'Вывод ячейки');
      if (image) return <div className="nb-output nb-output--image">{image}</div>;
      if (data['text/markdown']) return <div className="nb-output"><Markdown text={join(data['text/markdown'])} /></div>;
      if (data['text/plain']) return <pre className="nb-pre nb-output">{clip(stripAnsi(join(data['text/plain'])))}</pre>;
      if (Object.keys(data).length) return <div className="nb-output nb-output--skipped">Интерактивный вывод (HTML, виджет) здесь не показывается</div>;
      return null;
    }
    default:
      return null;
  }
}

// ── Markdown: небольшое безопасное подмножество ──────────────────────

function Markdown({ text, attachments }: { text: string; attachments?: Record<string, MimeBundle> }) {
  const lines = text.replace(/\r\n?/g, '\n').split('\n');
  const blocks: ReactNode[] = [];
  const inline = (s: string) => renderInline(s, attachments);
  let i = 0;
  while (i < lines.length) {
    const line = lines[i];
    const fence = /^\s*(```|~~~)/.exec(line);
    if (fence) {
      const body: string[] = [];
      i++;
      while (i < lines.length && !lines[i].trimStart().startsWith(fence[1])) body.push(lines[i++]);
      i++;
      blocks.push(<pre className="nb-pre" key={blocks.length}>{body.join('\n')}</pre>);
      continue;
    }
    const heading = /^(#{1,6})\s+(.*)$/.exec(line);
    if (heading) {
      const Tag = `h${Math.min(6, heading[1].length + 1)}` as 'h2';
      blocks.push(<Tag className="nb-heading" key={blocks.length}>{inline(heading[2].replace(/\s+#+\s*$/, ''))}</Tag>);
      i++;
      continue;
    }
    if (/^\s*([-*_])(\s*\1){2,}\s*$/.test(line)) {
      blocks.push(<hr key={blocks.length} />);
      i++;
      continue;
    }
    if (/^\s*>/.test(line)) {
      const body: string[] = [];
      while (i < lines.length && /^\s*>/.test(lines[i])) body.push(lines[i++].replace(/^\s*>\s?/, ''));
      blocks.push(<blockquote key={blocks.length}><Markdown attachments={attachments} text={body.join('\n')} /></blockquote>);
      continue;
    }
    const listItem = /^\s*([-*+]|\d+[.)])\s+/;
    if (listItem.test(line)) {
      const ordered = /^\s*\d/.test(line);
      const items: string[] = [];
      while (i < lines.length && (listItem.test(lines[i]) || (items.length && /^\s{2,}\S/.test(lines[i])))) {
        if (listItem.test(lines[i])) items.push(lines[i].replace(listItem, ''));
        else items[items.length - 1] += ` ${lines[i].trim()}`;
        i++;
      }
      const List = ordered ? 'ol' : 'ul';
      blocks.push(<List key={blocks.length}>{items.map((it, k) => <li key={k}>{inline(it)}</li>)}</List>);
      continue;
    }
    if (!line.trim()) {
      i++;
      continue;
    }
    const para: string[] = [];
    while (i < lines.length && lines[i].trim() && !/^\s*(```|~~~|#{1,6}\s|>|[-*+]\s|\d+[.)]\s)/.test(lines[i])) para.push(lines[i++]);
    if (para.length === 0) para.push(lines[i++]);
    blocks.push(<p key={blocks.length}>{para.map((p, k) => <Fragment key={k}>{k > 0 && <br />}{inline(p)}</Fragment>)}</p>);
  }
  return <>{blocks}</>;
}

const INLINE = /(`[^`]+`)|(!\[([^\]]*)\]\(([^)\s]+)[^)]*\))|(\[([^\]]+)\]\(([^)\s]+)[^)]*\))|(\*\*[^*]+\*\*|__[^_]+__)|(\*[^*\s][^*]*\*|_[^_\s][^_]*_)|(<br\s*\/?>)/g;

function renderInline(text: string, attachments?: Record<string, MimeBundle>): ReactNode[] {
  const out: ReactNode[] = [];
  let last = 0;
  for (const m of text.matchAll(INLINE)) {
    if (m.index > last) out.push(text.slice(last, m.index));
    const k = out.length;
    if (m[1]) out.push(<code key={k}>{m[1].slice(1, -1)}</code>);
    else if (m[2]) {
      // Картинки только из вложений самой ячейки; внешние — подписью
      const name = m[4].startsWith('attachment:') ? m[4].slice('attachment:'.length) : null;
      const img = name ? imageOf(attachments?.[name], m[3]) : null;
      out.push(img ? <Fragment key={k}>{img}</Fragment> : <span className="text-muted" key={k}>[изображение{m[3] ? `: ${m[3]}` : ''}]</span>);
    } else if (m[5]) {
      const href = m[7];
      out.push(/^(https?:|mailto:)/i.test(href)
        ? <a href={href} key={k} rel="noreferrer noopener" target="_blank">{m[6]}</a>
        : <Fragment key={k}>{m[6]}</Fragment>);
    } else if (m[8]) out.push(<b key={k}>{m[8].slice(2, -2)}</b>);
    else if (m[9]) out.push(<i key={k}>{m[9].slice(1, -1)}</i>);
    else if (m[10]) out.push(<br key={k} />);
    last = m.index + m[0].length;
  }
  if (last < text.length) out.push(text.slice(last));
  return out;
}
