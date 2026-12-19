import { useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { CalendarDays, Check, Clock3, Headphones, MessageSquareText, Route, UserRound } from 'lucide-react'
import { useLocation, useParams } from 'react-router-dom'
import { BackLink, Empty, Feedback, Loading, MediaPlayer, StatusBadge } from '../../components/ui'
import { actions, formatDate, historyLabels, pendingRecipient, statuses } from '../../i18n/uz'
import { apiRoot, ApiError, errorText, get, write } from '../../lib/api'
import type { Action, Detail, HistoryItem } from '../../lib/types'
import { refreshInterval } from './Staff'

export function AppealDetail() {
  const { id } = useParams<{ id: string }>()
  const queue = useLocation().state?.queue
  const client = useQueryClient()
  const [action, setAction] = useState<Action>()
  const [error, setError] = useState('')
  const [success, setSuccess] = useState('')
  const [busy, setBusy] = useState(false)
  const detail = useQuery({
    queryKey: ['staff-data', 'detail', id], queryFn: ({ signal }) => get<Detail>(`/appeals/${id}`, signal),
    refetchInterval: refreshInterval, refetchOnWindowFocus: 'always',
  })
  const history = useQuery({
    queryKey: ['staff-data', 'history', id],
    queryFn: ({ signal }) => get<HistoryItem[]>(`/appeals/${id}/history`, signal),
    enabled: detail.isSuccess, refetchInterval: refreshInterval,
  })
  const info = detail.data

  async function act(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!action || !info || busy) return
    const form = new FormData(event.currentTarget)
    const field = (name: string) => String(form.get(name) ?? '').trim() || undefined
    const date = field('deadline')
    setBusy(true)
    setError('')
    setSuccess('')
    try {
      await write(`/appeals/${id}/${action.toLowerCase()}`, {
        version: info.appeal.version,
        organizationId: field('organizationId'),
        userId: field('userId'),
        reason: field('reason'),
        body: field('body'),
        deadlineAt: date ? `${date}T23:59:59+05:00` : undefined,
      })
      setAction(undefined)
      setSuccess('Amal saqlandi.')
      await client.invalidateQueries({ queryKey: ['staff-data'] })
    } catch (failure) {
      setError(errorText(failure))
      if (failure instanceof ApiError && failure.status === 409) {
        setAction(undefined)
        await client.invalidateQueries({ queryKey: ['staff-data'] })
      }
    } finally { setBusy(false) }
  }

  const appeal = info?.appeal
  return <>
    <BackLink to={queue ?? "/staff/appeals"} label="Murojaatlar" />
    {detail.isError ? <Feedback>{errorText(detail.error)} <button className="inline-button" onClick={() => void detail.refetch()}>Qayta yuklash</button></Feedback>
      : !appeal || !info ? <Loading /> : <>
        <header className="staff-page-header row-spread detail-heading">
          <div><h1>{appeal.referenceNumber}</h1><p>Murojaat tafsilotlari</p></div>
          <StatusBadge value={appeal.status} />
        </header>
        <div className="detail-grid">
          <div className="detail-column">
            <section className="staff-card detail-card">
              <h2><Headphones size={20} aria-hidden="true" /> Asl yozuv</h2>
              <MediaPlayer type={appeal.mediaType} src={`${apiRoot}/appeals/${id}/media`} label="Murojaatning asl yozuvi" />
              <h2 className="detail-replies-heading"><MessageSquareText size={20} aria-hidden="true" /> Javoblar</h2>
              {info.replies.length ? info.replies.map((reply, index) => <article className="reply" key={reply.publishedAt + index}>
                <div className="row-spread"><strong>{index === 0 && appeal.respondedAt ? 'E’lon qilingan javob' : 'Avvalgi javob'}</strong>
                  <time dateTime={reply.publishedAt}>{formatDate(reply.publishedAt)}</time></div>
                <p className="plain-text">{reply.body}</p>
              </article>) : <Empty title="Hali javob yo‘q" />}
            </section>
          </div>
          <div className="detail-column">
            <section className="staff-card detail-card">
              <h2><UserRound size={20} aria-hidden="true" /> Murojaat ma’lumotlari</h2>
              <dl className="review-details detail-fields">
                <div><dt>Fuqaro</dt><dd>{appeal.fullName}</dd></div>
                <div><dt>Telefon</dt><dd><a href={`tel:${appeal.phone}`}>{appeal.phone}</a></dd></div>
                <div><dt>Dastlab tanlangan</dt><dd>{info.requestedOrganizationName ?? pendingRecipient}</dd></div>
                <div><dt>Joriy tashkilot</dt><dd>{appeal.recipientName ?? pendingRecipient}</dd></div>
                <div><dt>Mas’ul</dt><dd>{appeal.assigneeName ?? 'Belgilanmagan'}</dd></div>
              </dl>
              {!!info.actions.length && <div className="action-buttons" aria-label="Murojaat amallari">
                {info.actions.map((value) => <button type="button" key={value} className="button secondary"
                  disabled={busy} aria-pressed={action === value} onClick={() => { setAction(value); setSuccess(''); setError('') }}>
                  {actions[value]}
                </button>)}
              </div>}
              {success && <p className="success-text" role="status"><Check size={17} aria-hidden="true" /> {success}</p>}
              {error && <Feedback>{error}</Feedback>}
              {action && info.actions.includes(action) && <form className="form-stack action-form" key={action} onSubmit={act}>
                <h3>{actions[action]}</h3>
                {action === 'Route' && <>
                  <label>Qabul qiluvchi tashkilot<select name="organizationId" required defaultValue="">
                    <option value="" disabled>Tanlang</option>
                    {info.recipients.map((org) => <option key={org.id} value={org.id}>{org.name}</option>)}
                  </select></label>
                  <label className="check-label"><input type="checkbox" required /> Murojaatni ko‘rib chiqdim va tanlangan tashkilot murojaatni ko‘rishga vakolatli ekanini tekshirdim.</label>
                </>}
                {(action === 'Route' || action === 'Reopen') &&
                  <label>Sabab<textarea name="reason" rows={3} minLength={3} maxLength={1000} required /></label>}
                {action === 'Reopen' && <label>Yangi muddat (zarur bo‘lsa)<input name="deadline" type="date" />
                  <span className="hint">Muddat o‘tgan yakunlangan murojaat uchun yangi sanani belgilang.</span></label>}
                {action === 'Assign' && <label>Mas’ul xodim<select name="userId" required defaultValue="">
                  <option value="" disabled>{info.assignees.length ? 'Tanlang' : 'Faol xodim topilmadi'}</option>
                  {info.assignees.map((user) => <option key={user.id} value={user.id}>{user.fullName}</option>)}
                </select></label>}
                {action === 'Reply' && <label>Fuqaro ko‘radigan javob<textarea name="body" rows={5} maxLength={4000} required /></label>}
                {action === 'Close' && <p>Javobni ko‘rib chiqdingizmi? Tasdiqlasangiz, murojaat yakunlanadi.</p>}
                {action === 'Accept' && <p>Murojaatni ko‘rib chiqish uchun qabul qiling.</p>}
                {action === 'Start' && <p>Murojaat holati «Jarayonda»ga o‘zgaradi.</p>}
                <div className="button-row">
                  <button className="button primary" disabled={busy}>{busy ? 'Saqlanmoqda…' : 'Tasdiqlash'}</button>
                  <button type="button" className="button text-button" disabled={busy} onClick={() => setAction(undefined)}>Bekor qilish</button>
                </div>
              </form>}
            </section>
            <div className="staff-card appeal-dates">
              <span><CalendarDays size={18} aria-hidden="true" /><span>Yuborildi<strong>{formatDate(appeal.createdAt)}</strong></span></span>
              <span><Route size={18} aria-hidden="true" /><span>Ilk yo‘naltirish<strong>{formatDate(appeal.firstRoutedAt)}</strong></span></span>
              <span><Route size={18} aria-hidden="true" /><span>So‘nggi yo‘naltirish<strong>{formatDate(appeal.lastRoutedAt)}</strong></span></span>
              <span className={appeal.isOverdue ? 'field-error' : ''}><Clock3 size={18} aria-hidden="true" /><span>Muddat<strong>{formatDate(appeal.deadlineAt)}</strong>
                {appeal.isOverdue && <small>Muddati o‘tgan</small>}</span></span>
            </div>
          </div>
          <section className="staff-card detail-card history-card">
            <h2>Murojaat tarixi</h2>
            {history.isError ? <Feedback>{errorText(history.error)} <button className="inline-button" onClick={() => void history.refetch()}>Qayta yuklash</button></Feedback>
              : !history.data ? <Loading /> : <ol className="timeline">
                {history.data.map((item) => <li key={item.id}>
                  <div className="row-spread"><strong>{historyLabels[item.action]}</strong><time dateTime={item.createdAt}>{formatDate(item.createdAt)}</time></div>
                  <p>{item.actorName ?? (item.action === 'Created' ? 'Fuqaro' : 'Tizim')}
                    {item.toOrganizationName && item.action === 'Routed' ? ` · ${item.toOrganizationName}` : ''}
                    {item.assigneeName ? ` · ${item.assigneeName}` : ''}
                    {item.fromStatus !== item.toStatus ? ` · ${statuses[item.toStatus]}` : ''}</p>
                  {item.details && <p className="plain-text">{item.details}</p>}
                  {item.deadlineAt && <p>Avvalgi muddat {formatDate(item.previousDeadlineAt)} → {formatDate(item.deadlineAt)}</p>}
                </li>)}
              </ol>}
          </section>
        </div>
      </>}
  </>
}
