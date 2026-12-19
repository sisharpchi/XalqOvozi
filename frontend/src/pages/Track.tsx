import { useCallback, useState, type FormEvent } from 'react'
import { Search } from 'lucide-react'
import { useNavigate } from 'react-router-dom'
import { BackLink, Feedback, StatusBadge } from '../components/ui'
import { useKiosk } from '../features/appeals/useKiosk'
import { formatDate, pendingRecipient } from '../i18n/uz'
import { errorText, write } from '../lib/api'
import type { TrackingResult } from '../lib/types'

export function Track() {
  const [reference, setReference] = useState('')
  const [code, setCode] = useState('')
  const [result, setResult] = useState<TrackingResult>()
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const navigate = useNavigate()
  const finish = useCallback(() => navigate('/', { replace: true }), [navigate])
  const warning = useKiosk(Boolean(reference || code || result), busy, finish)

  async function track(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    setBusy(true)
    setError('')
    setResult(undefined)
    try {
      const found = await write<TrackingResult>('/public/appeals/track', { referenceNumber: reference.trim(), trackingCode: code.trim() })
      setResult(found)
      setCode('')
    } catch (failure) { setError(errorText(failure)) }
    finally { setBusy(false) }
  }

  return <div className="narrow public-flow">
    <BackLink />
    <section className="form-card">
      <div className="form-intro">
        <span className="section-icon"><Search size={23} aria-hidden="true" /></span>
        <h1>Murojaat holatini tekshirish</h1>
        <p className="lede">Qabul tasdig‘idagi murojaat raqami va maxfiy kodni kiriting.</p>
      </div>
      <form className="form-stack" onSubmit={track}>
        <label>Murojaat raqami<input value={reference} onChange={(e) => setReference(e.target.value)}
          placeholder="MR-2026-000001" autoComplete="off" spellCheck={false} maxLength={32} required /></label>
        <label>Maxfiy tekshirish kodi<input value={code} onChange={(e) => setCode(e.target.value)}
          type="password" autoComplete="off" maxLength={64} required /></label>
        {error && <Feedback>{error}</Feedback>}
        <button className="button primary full" disabled={busy}><Search size={20} aria-hidden="true" />{busy ? 'Tekshirilmoqda…' : 'Holatni tekshirish'}</button>
      </form>
      {result && <section className="tracking-result" aria-label="Murojaat natijasi" aria-live="polite">
        <div className="row-spread"><h2>{result.referenceNumber}</h2><StatusBadge value={result.status} /></div>
        <dl className="review-details">
          <div><dt>Qabul qiluvchi</dt><dd>{result.recipientName ?? pendingRecipient}</dd></div>
          <div><dt>Yuborilgan vaqt</dt><dd>{formatDate(result.submittedAt)}</dd></div>
          {result.routedAt && <div><dt>Yo‘naltirilgan vaqt</dt><dd>{formatDate(result.routedAt)}</dd></div>}
          {result.closedAt && <div><dt>Yakunlangan vaqt</dt><dd>{formatDate(result.closedAt)}</dd></div>}
        </dl>
        {result.reply ? <>
          <h3>{result.replyIsHistorical ? 'Avvalgi javob' : 'E’lon qilingan javob'}</h3>
          <p className="hint">{formatDate(result.reply.publishedAt)}</p>
          <p className="plain-text">{result.reply.body}</p>
        </> : <p className="hint">Javob hali e’lon qilinmagan.</p>}
        <button className="button secondary" type="button" onClick={finish}>Bosh sahifaga qaytish</button>
      </section>}
      {warning && <Feedback>Faolsizlik sababli sahifa 15 soniyada yopiladi. Davom etish uchun ekranga teging yoki tugma bosing.</Feedback>}
    </section>
  </div>
}
