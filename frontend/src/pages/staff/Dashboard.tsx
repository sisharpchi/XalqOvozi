import { useState, type FormEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ArrowRight, ArrowUpRight, ChartNoAxesColumn, ChevronDown, SlidersHorizontal, ChevronLeft, ChevronRight, CircleAlert, Mic, Search, Video } from 'lucide-react'
import { Link, useSearchParams } from 'react-router-dom'
import { Empty, Feedback, Loading, StatusBadge } from '../../components/ui'
import { formatDate, pendingRecipient, statuses } from '../../i18n/uz'
import { errorText, get } from '../../lib/api'
import type { Appeal, Dashboard as Stats, Organization, Page, Staff } from '../../lib/types'
import { refreshInterval } from './Staff'

export function Dashboard({ staff }: { staff: Staff }) {
  const triage = staff.isSupervisor || staff.isGlobal
  const personal = staff.role === 'OrganizationEmployee'
  const stats = useQuery({
    queryKey: ['staff-data', 'stats'], queryFn: ({ signal }) => get<Stats>('/dashboard/stats', signal),
    refetchInterval: refreshInterval, refetchOnWindowFocus: 'always',
  })
  const data = stats.data
  const [expanded, setExpanded] = useState(false)
  const showBreakdown = triage && !!data?.organizations.length

  return <>
    <header className="staff-page-header row-spread">
      <div>
        <h1>{personal ? 'Menga biriktirilgan murojaatlar' : 'Umumiy ko‘rinish'}</h1>
        <p>{staff.isGlobal ? 'Barcha tashkilotlar' : staff.organizationName}
          {data && <> · Yangilandi {formatDate(new Date(stats.dataUpdatedAt).toISOString())}</>}</p>
      </div>
      <Link className="button primary" to={triage ? '/staff/appeals?status=PendingRouting' : personal ? '/staff/appeals' : '/staff/appeals?status=New'}>
        {triage ? 'Saralash navbati' : personal ? 'Murojaatlarim' : 'Yangi murojaatlar'} <ArrowRight size={18} aria-hidden="true" />
      </Link>
    </header>
    {stats.isError ? <Feedback>{errorText(stats.error)} <button className="inline-button" onClick={() => void stats.refetch()}>Qayta yuklash</button></Feedback>
      : data ? <div className={showBreakdown ? 'overview split' : 'overview'}>
        <StatusSummary data={data} />
        {showBreakdown && <section className="staff-card breakdown">
          <h2 className="rank-title"><ChartNoAxesColumn size={20} aria-hidden="true" /> Tashkilotlar bo‘yicha</h2>
          <button type="button" className="rank-toggle" aria-expanded={expanded} aria-controls="rankings" onClick={() => setExpanded(!expanded)}>
            <ChartNoAxesColumn size={20} aria-hidden="true" /> Tashkilotlar bo‘yicha <ChevronDown size={18} aria-hidden="true" />
          </button>
          <div id="rankings" className="rankings">
            {data.organizations.map(({ name, count }, index) => <div className="breakdown-row" key={index}>
              <span>{name ?? pendingRecipient}</span><strong>{count}</strong>
              <meter min={0} max={Math.max(1, data.organizations[0].count)} value={count} aria-label={name ?? pendingRecipient} />
            </div>)}
          </div>
        </section>}
      </div> : <div className="staff-card"><Loading /></div>}
    <AppealList embedded />
  </>
}

function StatusSummary({ data }: { data: Stats }) {
  const groups = [
    { label: 'Yangi va saralashda', count: data.new },
    { label: 'Ish jarayonida', count: data.inProgress },
    { label: 'Javob berilgan', count: data.responded, filter: 'Responded' },
    { label: 'Yakunlangan', count: data.closed, filter: 'Closed' },
  ]
  // Overdue appeals overlap the status groups, so they stay outside the ring.
  const total = Math.max(data.total, 1)
  return <section className="staff-card summary">
    <div className="row-spread">
      <h2><Link to="/staff/appeals">Jami murojaatlar <ArrowUpRight size={17} aria-hidden="true" /></Link></h2>
      <Link className={data.overdue ? 'late urgent' : 'late'} to="/staff/appeals?overdue=true">
        <CircleAlert size={16} aria-hidden="true" /> Muddati o‘tgan <strong>{data.overdue}</strong>
      </Link>
    </div>
    <div className="distribution">
      <div className="status-ring">
        <svg viewBox="0 0 120 120" aria-hidden="true" fill="none" strokeWidth="14" transform="rotate(-90)">
          <circle cx="60" cy="60" r="52" stroke="var(--color-neutral100)" />
          {groups.map(({ label, count }, index) => {
            const start = groups.slice(0, index).reduce((sum, item) => sum + item.count, 0)
            return <circle key={label} cx="60" cy="60" r="52" pathLength={total}
              strokeDasharray={`${count} ${total}`} strokeDashoffset={-start} />
          })}
        </svg>
        <strong><span className="sr-only">Jami murojaatlar </span>{data.total}</strong>
      </div>
      <ul className="legend">
        {groups.map(({ label, count, filter }) => <li key={label}>
          {filter ? <Link to={`/staff/appeals?status=${filter}`}>{label} <ArrowUpRight size={15} aria-hidden="true" /></Link> : label}
          <strong>{count}</strong>
        </li>)}
      </ul>
    </div>
  </section>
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
  const extraCount = searchKeys.slice(2).filter(key => params.get(key)).length
  const [expanded, setExpanded] = useState(extraCount > 0)
  const [dateError, setDateError] = useState(false)
  function filter(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const next = new URLSearchParams()
    for (const key of searchKeys) {
      const value = String(form.get(key) ?? '').trim()
      if (value) next.set(key, value)
    }
    const from = next.get('from')
    const to = next.get('to')
    if (from && to && from > to) {
      setExpanded(true)
      setDateError(true)
      return
    }
    setDateError(false)
    setParams(next, { replace: embedded })
  }
  function page(number: number) {
    const next = new URLSearchParams(params)
    next.set('page', String(number))
    setParams(next, { replace: embedded })
  }
  return <section className="appeal-list">
    {!embedded && <header className="staff-page-header"><h1>Murojaatlar</h1><p>Murojaatlarni qidiring va ko‘rib chiqing.</p></header>}
    <div className="staff-card list-card">
      {embedded && <h2 className="list-heading">Murojaatlar {rows && <span>{rows.total}</span>}</h2>}
      <form className={expanded ? 'filters expanded' : 'filters'} key={signature + formVersion} onSubmit={filter}>
        <label className="filter-search">Qidiruv<span><Search size={18} aria-hidden="true" /><input name="search" maxLength={120} defaultValue={params.get('search') ?? ''} placeholder="Raqam, ism yoki telefon" /></span></label>
        <label>Holat<select name="status" defaultValue={params.get('status') ?? ''}>
          <option value="">Barcha holatlar</option>
          {Object.entries(statuses).map(([key, value]) => <option key={key} value={key}>{value}</option>)}
        </select></label>
        <button type="button" className="button secondary" aria-expanded={expanded} aria-controls="extra" onClick={() => setExpanded(!expanded)}>
          <SlidersHorizontal size={17} aria-hidden="true" /> Filtrlar {extraCount || ''}
        </button>
        <div id="extra" hidden={!expanded}>
          <label>Tashkilot<select key={orgs.data ? 'ready' : 'loading'} name="organizationId" defaultValue={params.get('organizationId') ?? ''}>
            <option value="">Barcha tashkilotlar</option>
            {orgs.data?.map((org) => <option value={org.id} key={org.id}>{org.name}</option>)}
          </select></label>
          <label>Yozuv turi<select name="mediaType" defaultValue={params.get('mediaType') ?? ''}>
            <option value="">Barchasi</option><option value="Audio">Ovozli</option><option value="Video">Video</option>
          </select></label>
          <label>Boshlanish sanasi<input name="from" onChange={() => setDateError(false)} type="date" defaultValue={params.get('from') ?? ''} /></label>
          <label>Tugash sanasi<input name="to" aria-invalid={dateError} aria-describedby={dateError ? "date-error" : undefined} onChange={() => setDateError(false)} type="date" defaultValue={params.get('to') ?? ''} /></label>
          <label className="check-label filter-overdue"><input type="checkbox" name="overdue" value="true" defaultChecked={params.get('overdue') === 'true'} /> Faqat kechikkan</label>
          {orgs.isError && <Feedback>{errorText(orgs.error)}</Feedback>}
        </div>
        <div className="filter-buttons">
          <button className={embedded ? "button secondary" : "button primary"}>Izlash</button>
          <button className="button text-button" type="button" onClick={() => {
            setParams({}, { replace: embedded })
            setFormVersion(i => i + 1)
            setDateError(false)
            setExpanded(false)
          }}>Tozalash</button>
        </div>
        {dateError && <p id="date-error" className="field-error" role="alert">Tugash sanasi boshlanish sanasidan oldin bo‘lmasligi kerak.</p>}
      </form>
      {appeals.isError ? <Feedback>{errorText(appeals.error)} <button className="inline-button" onClick={() => void appeals.refetch()}>Qayta yuklash</button></Feedback>
        : !rows ? <Loading /> : rows.items.length === 0
        ? <Empty title="Murojaatlar topilmadi">{signature ? 'Filtrlarni o‘zgartiring yoki tozalang.' : 'Yangi murojaatlar shu yerda paydo bo‘ladi.'}</Empty>
        : <>
          <div className="appeal-table">
            <div className="appeal-table-title" aria-hidden="true">
              <span>Yozuv</span><span>Murojaat</span><span>Qabul qiluvchi</span><span>Holat</span><span>Yuborildi</span>
            </div>
            <ul>{rows.items.map((appeal) => <li key={appeal.id}>
              <Link className="appeal-line" state={{ queue: '/staff/appeals' + (signature ? '?' + signature : '') }} to={`/staff/appeals/${appeal.id}`}>
                <span className={`appeal-kind media-${appeal.mediaType}`}>{appeal.mediaType === 'Audio' ? <Mic size={17} aria-hidden="true" /> : <Video size={17} aria-hidden="true" />}
                  {appeal.mediaType === 'Audio' ? 'Ovozli' : 'Video'}</span>
                <span className="appeal-person"><strong>{appeal.referenceNumber}</strong><span>{appeal.fullName}</span></span>
                <span className="appeal-org">{appeal.recipientName ?? pendingRecipient}</span>
                <span className="appeal-status"><StatusBadge value={appeal.status} />{appeal.isOverdue && <small className="field-error">Muddati o‘tgan</small>}</span>
                <time dateTime={appeal.createdAt}>{formatDate(appeal.createdAt)}</time>
                <ChevronRight className="row-arrow" size={18} aria-hidden="true" />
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
