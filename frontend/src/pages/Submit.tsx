import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ArrowLeft, ArrowRight, Check, CircleCheck, Copy, Printer, Send, ShieldCheck } from 'lucide-react'
import { Link, useNavigate } from 'react-router-dom'
import { BackLink, Feedback, Loading, MediaPlayer, StatusBadge } from '../components/ui'
import { Recorder, type Recording } from '../features/appeals/Recorder'
import { normalizePhone, secret } from '../features/appeals/media'
import { useKiosk } from '../features/appeals/useKiosk'
import { pendingRecipient, triage, formatDate } from '../i18n/uz'
import { ApiError, errorText, get, upload } from '../lib/api'
import type { MediaType, Receipt, Recipient } from '../lib/types'

type Step = 0 | 1 | 2
const steps = ['Ma’lumot', 'Yozuv', 'Tasdiqlash']
const initial = { fullName: '', phone: '+998 ', organizationId: '' }
type Draft = typeof initial
type Fields = Partial<Record<keyof Draft, string>>

export function Submit() {
  const navigate = useNavigate()
  const recipients = useQuery({ queryKey: ['recipients'], queryFn: ({ signal }) => get<Recipient[]>('/public/organizations', signal) })
  const [step, setStep] = useState<Step>(0)
  const [draft, setDraft] = useState(initial)
  const [fields, setFields] = useState<Fields>({})
  const [type, setType] = useState<MediaType>('Audio')
  const [recording, setRecording] = useState<Recording>()
  const [url, setUrl] = useState<string>()
  const [isRecording, setIsRecording] = useState(false)
  const [accepted, setAccepted] = useState(false)
  const [progress, setProgress] = useState<number>()
  const [error, setError] = useState('')
  const [receipt, setReceipt] = useState<(Receipt & { code: string })>()
  const secrets = useRef<{ key: string; code: string } | null>(null)
  const controller = useRef<AbortController | null>(null)
  const heading = useRef<HTMLHeadingElement | null>(null)
  const [copied, setCopied] = useState('')
  const busy = progress !== undefined
  const recipientName = recipients.data?.find((item) => item.id === draft.organizationId)?.name

  const finish = useCallback(() => navigate('/', { replace: true }), [navigate])
  const warning = useKiosk(step > 0 || draft.fullName !== '' || draft.phone !== initial.phone ||
    draft.organizationId !== '' || Boolean(receipt), isRecording || busy, finish)

  useEffect(() => () => { if (url) URL.revokeObjectURL(url) }, [url])

  useEffect(() => () => controller.current?.abort(), [])
  useEffect(() => {
    heading.current?.focus({ preventScroll: true })
    window.scrollTo(0, 0)
  }, [step, receipt])

  function edit(key: keyof Draft, value: string) {
    secrets.current = null
    setDraft((previous) => ({ ...previous, [key]: value }))
    setFields((previous) => ({ ...previous, [key]: undefined }))
  }

  function changeRecording(value?: Recording) {
    secrets.current = null
    setUrl(value ? URL.createObjectURL(value.file) : undefined)
    setRecording(value)
    setError('')
  }

  function advance(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const nextErrors: Fields = {}
    const name = draft.fullName.trim().normalize()
    const phone = normalizePhone(draft.phone)
    if (name.length < 2 || !/^\p{L}[\p{L}\p{M} ’ʻʼ‘'-]*$/u.test(name))
      nextErrors.fullName = 'Ism va familiyangizni kiriting.'
    if (!phone) nextErrors.phone = 'Telefon raqami +998 va 9 ta raqamdan iborat bo‘lsin.'
    if (draft.organizationId && !recipientName) nextErrors.organizationId = 'Faol tashkilotni tanlang.'
    setFields(nextErrors)
    if (Object.keys(nextErrors).length) {
      document.getElementById(Object.keys(nextErrors)[0])?.focus()
      return
    }
    setDraft({ ...draft, fullName: name, phone: phone! })
    setStep(1)
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!recording || !accepted || controller.current) return
    const attempt = new AbortController()
    controller.current = attempt
    const credentials = secrets.current ??= { key: secret(), code: secret() }
    const form = new FormData()
    form.append('fullName', draft.fullName)
    form.append('phone', draft.phone)
    if (draft.organizationId) form.append('organizationId', draft.organizationId)
    form.append('mediaType', type.toLowerCase())
    form.append('consentAccepted', 'true')
    form.append('consentVersion', 'demo-1')
    form.append('submissionKey', credentials.key)
    form.append('trackingCode', credentials.code)
    form.append('media', recording.file, recording.name)

    setProgress(0)
    setError('')
    try {
      const response = await upload(form, setProgress, attempt.signal)
      setReceipt({ ...response, code: credentials.code })
      setDraft(initial)
      setAccepted(false)
      changeRecording()
    } catch (failure) {
      if (attempt.signal.aborted) return
      setError(failure instanceof ApiError ? failure.message :
        'Yuborish tasdiqlanmadi. Yozuvingiz saqlanib turibdi. Qayta yuborish tugmasini bosing.')
    } finally {
      controller.current = null
      setProgress(undefined)
    }
  }

  if (receipt) return <div className="narrow public-flow receipt-page">
    <section className="form-card receipt" aria-labelledby="receipt-title">
      <span className="section-icon"><CircleCheck size={28} aria-hidden="true" /></span>
      <h1 id="receipt-title" ref={heading} tabIndex={-1}>Qabul qilindi!</h1>
      <p className="lede">Holatni tekshirish uchun raqam va maxfiy kodni saqlang. Kodni boshqalar bilan ulashmang.</p>
      <dl className="receipt-details">
        <div><dt>Murojaat raqami</dt><dd>{receipt.referenceNumber}</dd></div>
        <div><dt>Maxfiy tekshirish kodi</dt><dd className="secret-code">{receipt.code}</dd></div>
        <div><dt>Qabul qiluvchi</dt><dd>{receipt.recipientName ?? pendingRecipient}</dd></div>
        <div><dt>Yuborilgan vaqt</dt><dd>{formatDate(receipt.submittedAt)}</dd></div>
        <div><dt>Holati</dt><dd><StatusBadge value={receipt.status} /></dd></div>
      </dl>
      <div className="button-row no-print">
        <button className="button secondary" type="button" onClick={async () => {
          try {
            await navigator.clipboard.writeText(`${receipt.referenceNumber}\n${receipt.code}`)
            setCopied('Raqam va kod nusxalandi.')
          } catch { setCopied('Nusxalab bo‘lmadi. Raqam va kodni qo‘lda belgilang.') }
        }}><Copy size={19} aria-hidden="true" /> Nusxa olish</button>
        <button className="button secondary" type="button" onClick={() => window.print()}><Printer size={20} aria-hidden="true" /> Chop etish</button>
      </div>
      <div className="no-print hint" role="status">{copied}</div>
      <div className="receipt-actions no-print">
        <Link className="button primary full" to="/track">Holatni tekshirish <ArrowRight size={20} aria-hidden="true" /></Link>
        <button className="button text-button" type="button" onClick={finish}>Bosh sahifaga qaytish</button>
      </div>
      {warning && <Feedback>Faolsizlik sababli ushbu sahifa 15 soniyada yopiladi. Davom etish uchun tugmani bosing yoki ekranga teging.</Feedback>}
    </section>
  </div>

  return <div className="narrow public-flow submission">
    {!busy && !isRecording && <BackLink />}
    <div className="wizard">
      <nav aria-label="Murojaat bosqichlari" className="steps">
        <ol>{steps.map((label, index) => <li aria-current={step === index ? 'step' : undefined}
          className={step >= index ? 'step-active' : ''} key={label}>
          <span className="step-number">{index < step ? <Check size={15} aria-hidden="true" /> : index + 1}</span><span>{label}</span>
        </li>)}</ol>
      </nav>
      <section className="form-card">
        {step === 0 && <>
          <h1 ref={heading} tabIndex={-1}>Murojaat yuborish</h1>
          <p className="lede">Avval aloqa ma’lumotlaringizni kiriting.</p>
          <form className="form-stack" noValidate onSubmit={advance}>
            <label htmlFor="fullName">Ism va familiyangiz</label>
            <input id="fullName" maxLength={120} required autoComplete="off" value={draft.fullName}
              aria-invalid={Boolean(fields.fullName)} aria-describedby={fields.fullName ? 'name-error' : undefined}
              onChange={(event) => edit('fullName', event.target.value)} />
            {fields.fullName && <p id="name-error" className="field-error" role="alert">{fields.fullName}</p>}
            <label htmlFor="phone">Telefon raqamingiz</label>
            <input type="tel" inputMode="tel" id="phone" maxLength={40} required autoComplete="off" value={draft.phone}
              aria-invalid={Boolean(fields.phone)} aria-describedby={fields.phone ? 'phone-error' : undefined}
              onChange={(event) => edit('phone', event.target.value)} />
            {fields.phone && <p id="phone-error" className="field-error" role="alert">{fields.phone}</p>}
            <label htmlFor="organizationId">Qaysi tashkilotga?</label>
            <select id="organizationId" value={draft.organizationId} onChange={(event) => edit('organizationId', event.target.value)}>
              <option value="">{triage}</option>
              {recipients.data?.map((org) => <option value={org.id} key={org.id}>{org.name}</option>)}
            </select>
            {fields.organizationId && <p className="field-error" role="alert">{fields.organizationId}</p>}
            {recipients.isPending && <Loading label="Tashkilotlar yuklanmoqda…" />}
            {recipients.isError && <Feedback>{errorText(recipients.error)} <button className="inline-button" type="button" onClick={() => void recipients.refetch()}>Qayta yuklash</button></Feedback>}
            <p className="hint">Qaysi tashkilot vakolatli ekaniga ishonchingiz komil bo‘lmasa, murojaatni hokimlik tekshirishi uchun qoldiring.</p>
            <button className="button primary full">Davom etish <ArrowRight size={20} aria-hidden="true" /></button>
          </form>
        </>}

        {step === 1 && <>
          <h1 ref={heading} tabIndex={-1}>Murojaatingizni yozing</h1>
          <p className="lede">Muammoingizni, manzilini va qanday yordam kerakligini gapirib bering.</p>
          <div className="form-stack">
            <Recorder type={type} recording={recording} url={url} onType={(value) => { setType(value); changeRecording() }}
              onRecording={changeRecording} onActive={setIsRecording} />
            {!isRecording && <div className="button-row row-spread">
              <button className="button text-button" type="button" onClick={() => setStep(0)}><ArrowLeft size={19} aria-hidden="true" /> Orqaga</button>
              <button className="button primary" type="button" disabled={!recording} onClick={() => setStep(2)}>Tasdiqlashga o‘tish <ArrowRight size={19} aria-hidden="true" /></button>
            </div>}
          </div>
        </>}

        {step === 2 && <>
          <h1 ref={heading} tabIndex={-1}>Murojaatni tasdiqlang</h1>
          <p className="lede">Yuborishdan oldin ma’lumot va yozuvni tekshiring.</p>
          <dl className="review-details">
            <div><dt>Ism va familiya</dt><dd>{draft.fullName}</dd></div>
            <div><dt>Telefon</dt><dd>{draft.phone}</dd></div>
            <div><dt>Qabul qiluvchi</dt><dd>{recipientName ?? pendingRecipient}</dd></div>
          </dl>
          <form onSubmit={submit} className="form-stack">
            {url && <MediaPlayer type={type} src={url} label="Murojaat yozuvi" />}
            <button className="button text-button" type="button" disabled={busy} onClick={() => setStep(1)}><ArrowLeft size={18} aria-hidden="true" /> Yozuvga qaytish</button>
            <details className="privacy">
              <summary><ShieldCheck size={19} aria-hidden="true" /> Maxfiylik shartlari</summary>
              <p>Bu namoyish portali. Faqat to‘qima ism, telefon va yozuvdan foydalaning. Kiritilgan ma’lumotlar murojaatga javob tayyorlash uchun saqlanadi va vakolatli xodimlarga ko‘rinadi.</p>
            </details>
            <label className="check-label"><input type="checkbox" checked={accepted} disabled={busy}
              onChange={(event) => setAccepted(event.target.checked)} required /> Maxfiylik shartlariga roziman</label>
            {error && <Feedback>{error}</Feedback>}
            {busy && <div className="upload-progress">
              <progress value={progress} max={100} aria-label="Yuklash jarayoni" />
              <span aria-live="polite">{progress === 100 ? 'Yuklandi. Server tasdig‘i kutilmoqda…' : 'Fayl yuborilmoqda…'}</span>
              {progress !== 100 && <span aria-hidden="true">{progress}%</span>}
            </div>}
            <button className="button primary full" disabled={busy || !accepted}><Send size={19} aria-hidden="true" />
              {busy ? 'Yuborilmoqda…' : error ? 'Qayta yuborish' : 'Murojaatni yuborish'}</button>
          </form>
        </>}
        {warning && <Feedback>Faolsizlik sababli ma’lumotlar 15 soniyada tozalanadi. Davom etish uchun ekranga teging yoki tugma bosing.</Feedback>}
      </section>
    </div>
  </div>
}
