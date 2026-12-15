import { useState } from 'react';
import { Link, Navigate, useLocation, useNavigate } from 'react-router';
import { ApiError } from '../api/client';
import { useSession } from '../auth/session';
import authCss from '../styles/pages/auth.css?inline';
import authorizationCss from '../styles/pages/authorization.css?inline';
import { IconAlert, IconArrowRight, IconDoc, IconLock, IconPen, IconTable, IconUser } from '../ui/icons';
import { PageStyle } from '../ui/PageStyle';
import { errorText, PasswordInput } from '../ui/ui';

type Field = 'fullName' | 'login' | 'password' | 'repeat';

/** authorization.html; с register — самостоятельная регистрация преподавателя (П-1.6) в том же оформлении. */
export default function Login({ register: isRegister = false }: { register?: boolean }) {
  const { me, login, register } = useSession();
  const navigate = useNavigate();
  const location = useLocation();
  const from = (location.state as { from?: string } | null)?.from ?? '/';
  const [form, setForm] = useState({ fullName: '', login: '', password: '', repeat: '' });
  const [error, setError] = useState<{ title: string; hint?: string } | null>(null);
  const [busy, setBusy] = useState(false);

  if (me) return <Navigate to={me.mustChangePassword ? '/profile/password' : from} replace />;

  async function submitRegister() {
    setError(null);
    if (!form.fullName.trim() || !form.login.trim() || !form.password) {
      setError({ title: 'Заполните ФИО, логин и пароль' });
      return;
    }
    if (form.password !== form.repeat) {
      setError({ title: 'Пароли не совпадают' });
      return;
    }
    setBusy(true);
    try {
      await register(form.fullName.trim(), form.login.trim(), form.password);
      navigate('/', { replace: true });
    } catch (e) {
      setError({ title: errorText(e) });
    } finally {
      setBusy(false);
    }
  }

  async function submit() {
    if (isRegister) return submitRegister();
    setError(null);
    if (!form.login.trim() || !form.password) {
      setError({ title: 'Введите логин и пароль' });
      return;
    }
    setBusy(true);
    try {
      const profile = await login(form.login.trim(), form.password);
      navigate(profile.mustChangePassword ? '/profile/password' : from, { replace: true });
    } catch (e) {
      setError(e instanceof ApiError && e.status === 401
        ? { title: 'Неверный логин или пароль', hint: 'Проверьте раскладку и Caps Lock' }
        : { title: errorText(e) });
    } finally {
      setBusy(false);
    }
  }

  const onKey = (e: React.KeyboardEvent) => e.key === 'Enter' && submit();
  const set = (field: Field) => (e: React.ChangeEvent<HTMLInputElement>) => {
    setForm(f => ({ ...f, [field]: e.target.value }));
    setError(null);
  };

  return (
    <div className="auth-split">
      <PageStyle css={[authCss, authorizationCss]} />
      <div className="auth-aside">
        <div className="glow" />
        <div className="dots" />
        <div className="dots--secondary" />
        <div className="wordmark">
          <span className="logo-mark">f</span>
          <div>fiit<i>.hometask</i></div>
        </div>
        <div className="headline">Проверка домашних работ без лишней рутины</div>
        <div className="subhead">Всё, что нужно преподавателю: от выдачи задания до проверки и выгрузки баллов в ведомость</div>
        <div className="mt-36 d-flex flex-col gap-16">
          <div className="feature-item"><span className="feature-item__icon"><IconDoc /></span>Задания и дедлайны по темам</div>
          <div className="feature-item"><span className="feature-item__icon"><IconPen /></span>Проверка прямо на PDF с пометками</div>
          <div className="feature-item"><span className="feature-item__icon"><IconTable /></span>Сводная таблица и выгрузка в Excel</div>
        </div>
      </div>
      <div className="auth-main">
        <div className="card">
          <div>
            <h1>{isRegister ? 'Регистрация' : 'Вход'}</h1>
            <div className="text-muted mt-8">
              {isRegister ? 'Аккаунт преподавателя: создавайте свои курсы, коллеги смогут добавить вас в свои' : 'С возвращением! Введите логин и пароль'}
            </div>
          </div>
          {isRegister && (
            <label>ФИО
              <div className="field">
                <IconUser />
                <input autoComplete="name" autoFocus className="input" onChange={set('fullName')} onKeyDown={onKey} placeholder="Иванов Иван Иванович" type="text" value={form.fullName} />
              </div>
            </label>
          )}
          <label>Логин
            <div className="field">
              <IconUser />
              <input autoComplete="username" autoFocus={!isRegister} className="input" onChange={set('login')} onKeyDown={onKey} placeholder={isRegister ? "ivanov или ivanov@urfu.ru" : "happy_person"} type="text" value={form.login} />
            </div>
          </label>
          <label>Пароль
            <div className="field">
              <IconLock />
              <PasswordInput autoComplete={isRegister ? 'new-password' : 'current-password'} onChange={set('password')} onKeyDown={onKey} placeholder="••••••••" value={form.password} />
            </div>
          </label>
          {isRegister && (
            <label>Повторите пароль
              <div className="field">
                <IconLock />
                <PasswordInput autoComplete="new-password" onChange={set('repeat')} onKeyDown={onKey} placeholder="••••••••" value={form.repeat} />
              </div>
            </label>
          )}
          {error && (
            <div className="alert-error" role="alert">
              <IconAlert />
              <div>{error.title}{error.hint && <div className="fw-500 fs-13 mt-2">{error.hint}</div>}</div>
            </div>
          )}
          <button className="btn-primary" disabled={busy} onClick={submit} type="button">{isRegister ? 'Зарегистрироваться' : 'Войти'} <IconArrowRight /></button>
          <div className="text-muted fs-13">
            {isRegister
              ? <>Логин — латиница и цифры, можно почту; пароль — от 8 символов. Уже есть аккаунт? <Link to="/login">Войти</Link></>
              : <>Нет аккаунта? <Link to="/register">Зарегистрироваться</Link>. Сессия действует 14 дней</>}
          </div>
        </div>
      </div>
    </div>
  );
}
