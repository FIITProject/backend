import { useState } from 'react';
import { api } from '../api/api';
import type { SemesterDto } from '../api/types';
import { dateTime } from '../lib/format';
import { Alert, Loading, Modal, useAction, useConfirm, useLoad } from '../ui/ui';
import { CopyButton } from './course-admin/common';

/** Адрес CSV для IMPORTDATA: сайт и API на одном домене, поэтому собираем от адреса страницы. */
export const feedUrl = (token: string) => `${window.location.origin}/api/feeds/gradebook/${token}.csv`;

/**
 * Формула для ячейки Google Таблиц. Разделитель аргументов «;» — его понимает и русская, и английская локаль;
 * локаль en_US нужна, чтобы «4.5» читалось как число, а не как дата или текст.
 */
export const feedFormula = (token: string) => `=IMPORTDATA("${feedUrl(token)}"; ","; "en_US")`;

/** П-8.8: секретная ссылка на сводную для Google Таблиц — создать, скопировать формулу, перевыпустить, отключить. */
export function SheetsFeedModal({ open, onClose, subjectId, semester }: { open: boolean; onClose: () => void; subjectId: number; semester: SemesterDto }) {
  const state = useLoad(() => (open ? api.gradebookFeed(subjectId, semester) : Promise.resolve(null)), [open, subjectId, semester.year, semester.term]);
  const [override, setOverride] = useState<{ token: string | null; createdAt: string | null } | null>(null);
  const { run, busy } = useAction();
  const { confirm, dialog } = useConfirm();
  const feed = override ?? state.data;

  async function issue(reissue: boolean) {
    if (reissue && !(await confirm({
      title: 'Перевыпустить ссылку?',
      text: 'Старая ссылка сразу перестанет работать — в Google Таблице нужно будет заменить формулу на новую.',
      ok: 'Перевыпустить',
    }))) return;
    const result = await run(() => api.issueGradebookFeed(subjectId, semester));
    if (result) setOverride(result);
  }

  async function disable() {
    if (!(await confirm({ title: 'Отключить ссылку?', text: 'Таблица перестанет обновляться, данные в ней останутся как есть.', ok: 'Отключить', danger: true }))) return;
    if (await run(async () => { await api.deleteGradebookFeed(subjectId, semester); return true; }))
      setOverride({ token: null, createdAt: null });
  }

  const close = () => { setOverride(null); onClose(); };

  return (
    <>
      <Modal open={open} onClose={close} size="wide" title="Google Таблицы"
        actions={feed?.token
          ? <>
              <button className="btn-outline" disabled={busy} onClick={disable} type="button">Отключить</button>
              <button className="btn-outline" disabled={busy} onClick={() => issue(true)} type="button">Перевыпустить</button>
              <button className="btn-primary" onClick={close} type="button">Готово</button>
            </>
          : <button className="btn-primary" disabled={busy || !state.data} onClick={() => issue(false)} type="button">Создать ссылку</button>}>
        {state.error && !feed ? <Alert>{state.error}</Alert>
          : !feed ? <Loading />
          : !feed.token
            ? (
              <div className="modal__text">
                Сводная может сама подтягиваться в вашу Google Таблицу: фамилия, имя, группа, баллы по каждому заданию и итог.
                Контрольные и формулы держите на соседнем листе — он ссылается на лист со сводной.
                <br /><br />
                Ссылка секретная: кто её знает, видит баллы всех студентов предмета. Не публикуйте её в чатах со студентами.
              </div>
            )
            : (
              <div className="modal__text sheets-feed">
                <ol>
                  <li>В Google Таблице создайте отдельный лист, например «Сводная».</li>
                  <li>В ячейку <b>A1</b> вставьте формулу:</li>
                </ol>
                <div className="sheets-feed__row">
                  <code className="sheets-feed__code">{feedFormula(feed.token)}</code>
                  <CopyButton text={feedFormula(feed.token)}>Скопировать формулу</CopyButton>
                </div>
                <p>
                  Google обновляет данные примерно раз в час. Чтобы обновить сразу, вырежьте формулу и вставьте обратно.
                  Если таблица на английском и формула не принимается, замените в ней «;» на «,».
                </p>
                <div className="sheets-feed__row text-muted fs-14">
                  <span>Ссылка на CSV{feed.createdAt && <>, создана {dateTime(feed.createdAt)}</>}</span>
                  <CopyButton text={feedUrl(feed.token)} />
                </div>
              </div>
            )}
      </Modal>
      {dialog}
    </>
  );
}
