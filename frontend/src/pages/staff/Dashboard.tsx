import { useState, type FormEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ArrowRight, ChevronLeft, ChevronRight, CircleAlert, CircleCheck, ClipboardList, Clock3, Inbox, Mic, Search, Video } from 'lucide-react'
import { Link, useSearchParams } from 'react-router-dom'
import { Empty, Feedback, Loading, StatusBadge } from '../../components/ui'
import { formatDate, pendingRecipient, statuses } from '../../i18n/uz'
import { errorText, get } from '../../lib/api'
import type { Appeal, Dashboard as Stats, Organization, Page } from '../../lib/types'
import { refreshInterval } from './Staff'

export function Dashboard({ canTriage }: { canTriage: boolean }) {
  const stats = useQuery({
    queryKey: ['staff-data', 'stats'], queryFn: ({ signal }) => get<Stats>('/dashboard/stats', signal),
    refetchInterval: refreshInterval, refetchOnWindowFocus: 'always',
  })
  const data = stats.data
  const cards = data && [
    { label: 'Jami', value: data.total, Icon: ClipboardList, filter: '' },
    { label: 'Yangi va saralashda', value: data.new, Icon: Inbox, filter: 'status=New' },
    { label: 'Ish jarayonida', value: data.inProgress, Icon: Clock3, filter: 'status=InProgress' },
    { label: 'Yakunlangan', value: data.closed, Icon: CircleCheck, filter: 'status=Closed' },
    { label: 'Muddati o‘tgan', value: data.overdue, Icon: CircleAlert, filter: 'overdue=true' },
  ]

  return <>
    <header className="staff-page-header row-spread">
      <div><h1>Umumiy ko‘rinish</h1><p>Murojaatlar va ularning bajarilish holati</p></div>
      {canTriage && <Link className="button secondary" to="/staff/appeals?status=PendingRouting">Saralash navbati <ArrowRight size={18} aria-hidden="true" /></Link>}
    </header>
    {stats.isError ? <Feedback>{errorText(stats.error)} <button className="inline-button" onClick={() => void stats.refetch()}>Qayta yuklash</button></Feedback>
      : data && cards ? <>
        <div className="kpis">
          {cards.map(({ label, value, Icon, filter }) => <section key={label} className="kpi">
            <Icon size={21} aria-hidden="true" /><h2>{label}</h2><p>{value}</p>
            {!['Yangi va saralashda', 'Ish jarayonida'].includes(label) &&
              <Link className="kpi-link" to={`/staff/appeals?${filter}`} aria-label={`${label} murojaatlarni ko‘rish`} />}
          </section>)}
        </div>
        <div className="dashboard-update">
          <Link to="/staff/appeals?status=Responded">Javob berilgan, yakunlash kutilmoqda ({data.responded})</Link>
          <span>Yangilandi {formatDate(new Date(stats.dataUpdatedAt).toISOString())}</span>
        </div>
        {data.organizations.length > 0 && <section className="staff-card breakdown">
          <h2>Tashkilotlar bo‘yicha</h2>
          {data.organizations.map(({ name, count }) => <div className="breakdown-row" key={name ?? 'pending'}>
            <span>{name ?? pendingRecipient}</span>
            <meter min={0} max={Math.max(1, data.organizations[0].count)} value={count} aria-label={`${name ?? pendingRecipient}: ${count} ta`} />
            <strong>{count}</strong>
          </div>)}
        </section>}
      </> : <div className="staff-card"><Loading /></div>}
    <AppealList embedded />
  </>
}

const searchKeys = ['search', 'status', 'organizationId', 'mediaType', 'overdue', 'from', 'to'] as const

export function AppealList({ embedded = false }: { embedded?: boolean }) {
  const [params, setParams] = useSearchParams()
  const signature = params.toString()
  const appeals = useQuery({
    queryKey: ['staff-data', 'appeals', signature],
    queryFn: ({ signal }) => get<Page<Appeal>>('/appeals?' + signature, signal),
    refetchInterval: refreshInterval, refetchOnWindowFocus: 'always',
  })
  const orgs = useQuery({
    queryKey: ['staff-data', 'organizations'], queryFn: ({ signal }) => get<Organization[]>('/organizations', signal),
  })
  const rows = appeals.data
  const [formVersion, setFormVersion] = useState(0)
  function filter(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const next = new URLSearchParams()
    for (const key of searchKeys) {
      const value = String(form.get(key) ?? '').trim()
      if (value) next.set(key, value)
    }
    setParams(next, { replace: embedded })
  }
  function page(number: number) {
    const next = new URLSearchParams(params)
    next.set('page', String(number))
    setParams(next, { replace: embedded })
  }
  return <section className="appeal-list">
    {embedded ? <h2 className="list-heading">Murojaatlar</h2> : <header className="staff-page-header"><h1>Murojaatlar</h1><p>Murojaatlarni qidiring va ko‘rib chiqing.</p></header>}
    <div className="staff-card list-card">
      <form className="filters" key={signature + formVersion} onSubmit={filter}>
        <label className="filter-search">Qidiruv<input name="search" maxLength={120} defaultValue={params.get('search') ?? ''} placeholder="Raqam, ism yoki telefon" /></label>
        <label>Holat<select name="status" defaultValue={params.get('status') ?? ''}>
          <option value="">Barcha holatlar</option>
          {Object.entries(statuses).map(([key, value]) => <option key={key} value={key}>{value}</option>)}
        </select></label>
        <label>Tashkilot<select name="organizationId" defaultValue={params.get('organizationId') ?? ''}>
          <option value="">Barcha tashkilotlar</option>
          {orgs.data?.map((org) => <option value={org.id} key={org.id}>{org.name}</option>)}
        </select></label>
        <label>Yozuv turi<select name="mediaType" defaultValue={params.get('mediaType') ?? ''}>
          <option value="">Barchasi</option><option value="Audio">Ovozli</option><option value="Video">Video</option>
        </select></label>
        <label>Boshlanish sanasi<input name="from" type="date" defaultValue={params.get('from') ?? ''} /></label>
        <label>Tugash sanasi<input name="to" type="date" defaultValue={params.get('to') ?? ''} /></label>
        <label className="check-label filter-overdue"><input type="checkbox" name="overdue" value="true" defaultChecked={params.get('overdue') === 'true'} /> Faqat kechikkan</label>
        <div className="filter-buttons">
          <button className="button primary"><Search size={17} aria-hidden="true" /> Izlash</button>
          <button className="button text-button" type="button" onClick={() => { setParams({}, { replace: embedded }); setFormVersion((i) => i + 1) }}>Tozalash</button>
        </div>
      </form>
      {appeals.isError ? <Feedback>{errorText(appeals.error)} <button className="inline-button" onClick={() => void appeals.refetch()}>Qayta yuklash</button></Feedback>
        : !rows ? <Loading /> : rows.items.length === 0
        ? <Empty title="Murojaatlar topilmadi">Yangi murojaatlar shu yerda paydo bo‘ladi. Filtrlarni o‘zgartirib ko‘ring.</Empty>
        : <>
          <div className="appeal-table">
            <div className="appeal-table-title" aria-hidden="true">
              <span>Murojaat</span><span>Qabul qiluvchi</span><span>Yozuv</span><span>Holat</span><span>Yuborildi</span>
            </div>
            <ul>{rows.items.map((appeal) => <li key={appeal.id}>
              <Link className="appeal-line" to={`/staff/appeals/${appeal.id}`}>
                <span className="appeal-person"><strong>{appeal.referenceNumber}</strong><span>{appeal.fullName}</span></span>
                <span className="appeal-org">{appeal.recipientName ?? pendingRecipient}</span>
                <span className="appeal-kind">{appeal.mediaType === 'Audio' ? <Mic size={17} aria-hidden="true" /> : <Video size={17} aria-hidden="true" />}
                  {appeal.mediaType === 'Audio' ? 'Ovozli' : 'Video'}</span>
                <span className="appeal-status"><StatusBadge value={appeal.status} />{appeal.isOverdue && <small className="field-error">Muddati o‘tgan</small>}</span>
                <time dateTime={appeal.createdAt}>{formatDate(appeal.createdAt)}</time>
              </Link>
            </li>)}</ul>
          </div>
          <div className="pagination row-spread">
            <span>{rows.total} ta murojaat · {rows.pageNumber}/{Math.ceil(rows.total / rows.pageSize)} sahifa</span>
            <div className="button-row">
              <button className="button secondary" type="button" disabled={rows.pageNumber === 1} onClick={() => page(rows.pageNumber - 1)}>
                <ChevronLeft size={18} aria-hidden="true" /> Oldingi</button>
              <button className="button secondary" type="button" disabled={rows.pageNumber * rows.pageSize >= rows.total} onClick={() => page(rows.pageNumber + 1)}>
                Keyingi <ChevronRight size={18} aria-hidden="true" /></button>
            </div>
          </div>
        </>}
    </div>
  </section>
}
