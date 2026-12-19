import { useLayoutEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Building2, KeyRound, Pencil, Plus, Search, X } from 'lucide-react'
import { Empty, Feedback, Loading } from '../../components/ui'
import { roles } from '../../i18n/uz'
import { errorText, get, write } from '../../lib/api'
import type { Account, Organization, OrganizationType, Role, Staff } from '../../lib/types'

const roots = ['staff-data', 'organizations']
const hRoles: Role[] = ['HokimlikAdmin', 'HokimlikOperator']
const oRoles: Role[] = ['OrganizationAdmin', 'OrganizationEmployee']

function useOrganizations() {
  return useQuery({
    queryKey: roots, queryFn: ({ signal }) => get<Organization[]>('/organizations', signal),
  })
}

function Editor({ title, children, onSave, onClose }: {
  title: string; children: ReactNode; onSave: (data: FormData) => Promise<unknown>; onClose: () => void
}) {
  const dialog = useRef<HTMLDialogElement>(null)
  useLayoutEffect(() => {
    const panel = dialog.current!
    panel.showModal()
    return () => panel.close()
  }, [])
  const client = useQueryClient()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const data = new FormData(event.currentTarget)
    setBusy(true)
    setError('')
    try {
      await onSave(data)
      await client.invalidateQueries({ queryKey: ['staff-data'] })
      onClose()
    } catch (failure) { setError(errorText(failure)) }
    finally { setBusy(false) }
  }
  return <dialog className="staff-editor" ref={dialog} aria-labelledby="editor-title"
    onCancel={event => { event.preventDefault(); if (!busy) onClose() }}>
    <header className="row-spread">
      <h2 id="editor-title">{title}</h2>
      <button type="button" className="close-editor" aria-label="Yopish" onClick={onClose} disabled={busy}><X aria-hidden="true" /></button>
    </header>
    <form className="form-stack" onSubmit={submit}>
      {children}
      {error && <Feedback>{error}</Feedback>}
      <div className="button-row">
        <button className="button primary" disabled={busy}>{busy ? 'Saqlanmoqda…' : 'Saqlash'}</button>
        <button className="button text-button" type="button" onClick={onClose} disabled={busy}>Bekor qilish</button>
      </div>
    </form>
  </dialog>
}

function DirectorySearch({ value, onChange }: { value: string; onChange: (term: string) => void }) {
  return <label className="filter-search">Qidiruv<span>
    <Search size={18} aria-hidden="true" />
    <input type="search" maxLength={160} value={value} onChange={event => onChange(event.target.value)} />
  </span></label>
}

function matches(term: string, ...fields: (string | undefined)[]) {
  return fields.join(' ').toLowerCase().includes(term.trim().toLowerCase())
}
const text = (form: FormData, name: string) => String(form.get(name) ?? '').trim()

function OrganizationEditor({ current, organizations, onClose }: { current?: Organization; organizations: Organization[]; onClose: () => void }) {
  const [type, setType] = useState<OrganizationType>(current?.type ?? 'Organization')
  return <Editor title={current ? 'Tashkilotni tahrirlash' : 'Yangi tashkilot'} onClose={onClose} onSave={(form) => {
    const body = { name: text(form, 'name'), type, parentId: current?.parentId || text(form, 'parentId') || null,
      isActive: form.has('isActive'), isPublic: form.has('isPublic') }
    return write('/organizations' + (current ? `/${current.id}` : ''), body, current ? 'PATCH' : 'POST')
  }}>
    <label>Nomi<input name="name" defaultValue={current?.name} minLength={2} maxLength={160} required /></label>
    <label>Turi<select value={type} onChange={(event) => setType(event.target.value as OrganizationType)} disabled={Boolean(current)}>
      <option value="Organization">Tashkilot</option><option value="Hokimlik">Hokimlik</option>
    </select></label>
    {type === 'Organization' && <label>Nazorat qiluvchi hokimlik
      <select name="parentId" defaultValue={current?.parentId ?? ''} disabled={Boolean(current)} required>
        <option value="" disabled>Tanlang</option>
        {organizations.filter((org) => org.type === 'Hokimlik' && (org.isActive || org.id === current?.parentId))
          .map((org) => <option key={org.id} value={org.id}>{org.name}</option>)}
      </select>
    </label>}
    <label className="check-label"><input type="checkbox" name="isActive" defaultChecked={current?.isActive ?? true} /> Faol tashkilot</label>
    <label className="check-label"><input type="checkbox" name="isPublic" defaultChecked={current?.isPublic ?? false} /> Fuqarolar ro‘yxatida ko‘rsatish</label>
  </Editor>
}

export function Organizations() {
  const query = useOrganizations()
  const [term, setTerm] = useState('')
  const filtered = query.data?.filter(org => matches(term, org.name, org.type === 'Hokimlik' ? 'Hokimlik' : 'Tashkilot'))
  const [editing, setEditing] = useState<Organization | 'new'>()
  return <>
    <header className="staff-page-header row-spread">
      <div><h1>Tashkilotlar</h1><p>Qabul qiluvchilar va ularning faoliyat holati</p></div>
      <button type="button" className="button primary" onClick={() => setEditing('new')}><Plus size={20} aria-hidden="true" /> Tashkilot qo‘shish</button>
    </header>
    {editing && query.data && <OrganizationEditor key={editing === 'new' ? 'new' : editing.id}
      current={editing === 'new' ? undefined : editing} organizations={query.data} onClose={() => setEditing(undefined)} />}
    <div className="staff-card directory">
      <DirectorySearch value={term} onChange={setTerm} />
      {query.isError ? <Feedback>{errorText(query.error)} <button className="inline-button" onClick={() => void query.refetch()}>Qayta yuklash</button></Feedback>
        : !query.data || !filtered ? <Loading /> : !filtered.length ? <Empty title="Tashkilotlar topilmadi" /> :
        <ul className="org-directory">
          <li className="directory-header" aria-hidden="true"><span>Tashkilot</span><span>Holat</span><span>Ro‘yxat</span></li>
          {filtered.map((org) => <li key={org.id}>
            <span className="directory-icon"><Building2 size={20} aria-hidden="true" /></span>
            <div className="directory-name"><strong>{org.name}</strong><span>{org.type === 'Hokimlik' ? 'Hokimlik' :
              query.data.find((entry) => entry.id === org.parentId)?.name || 'Tashkilot'}</span></div>
            <span className={org.isActive ? 'active-state' : 'inactive-state'}>{org.isActive ? 'Faol' : 'Nofaol'}</span>
            <span className="directory-visibility">{org.isPublic ? 'Ochiq ro‘yxatda' : 'Ichki'}</span>
            <button type="button" className="button secondary" onClick={() => setEditing(org)} aria-label={`${org.name}ni tahrirlash`}>
              <Pencil size={16} aria-hidden="true" /> Tahrirlash</button>
          </li>)}
        </ul>}
    </div>
  </>
}

function allowedRoles(staff: Staff, org?: Organization): Role[] {
  if (staff.isGlobal) return org ? (org.type === 'Hokimlik' ? hRoles : oRoles) : ['SuperAdmin']
  if (staff.role === 'HokimlikAdmin') return org?.id === staff.organizationId ? ['HokimlikOperator'] : org?.parentId === staff.organizationId ? oRoles : []
  return staff.role === 'OrganizationAdmin' && org?.id === staff.organizationId ? ['OrganizationEmployee'] : []
}

function AccountEditor({ staff, user, organizations, onClose }: {
  staff: Staff; user?: Account; organizations: Organization[]; onClose: () => void
}) {
  const options = organizations.filter((org) => (org.isActive || org.id === user?.organizationId) && allowedRoles(staff, org).length)
  const [orgId, setOrgId] = useState(user ? user.organizationId ?? '' : options[0]?.id ?? '')
  const roleOptions = allowedRoles(staff, options.find((org) => org.id === orgId))
  const [role, setRole] = useState<Role | undefined>(user?.role ?? roleOptions[0])
  return <Editor title={user ? 'Xodim hisobini tahrirlash' : 'Yangi xodim'} onClose={onClose} onSave={(form) => write(
    '/users' + (user ? `/${user.id}` : ''), {
      userName: text(form, 'userName'), fullName: text(form, 'fullName'), organizationId: orgId || null,
      role, isActive: form.has('isActive'), ...(!user ? { password: String(form.get('password') ?? '') } : {}),
    }, user ? 'PATCH' : 'POST')}>
    <label>Ism va familiya<input name="fullName" defaultValue={user?.fullName} minLength={2} maxLength={120} required /></label>
    <label>Login<input name="userName" defaultValue={user?.userName} minLength={3} maxLength={48} required autoComplete="off" /></label>
    <label>Tashkilot<select value={orgId} required={!staff.isGlobal} onChange={(event) => {
      const id = event.target.value
      setOrgId(id)
      setRole(allowedRoles(staff, options.find((org) => org.id === id))[0])
    }}>
      {staff.isGlobal && <option value="">Global boshqaruv</option>}
      {options.map((org) => <option value={org.id} key={org.id}>{org.name}</option>)}
    </select></label>
    <label>Rol<select value={role ?? ''} required onChange={(event) => setRole(event.target.value as Role)}>
      {roleOptions.map((item) => <option value={item} key={item}>{roles[item]}</option>)}
    </select></label>
    {!user && <PasswordField />}
    <label className="check-label"><input type="checkbox" name="isActive" defaultChecked={user?.isActive ?? true} /> Hisob faol</label>
  </Editor>
}

function PasswordField() {
  return <label><span id="password-name">Yangi parol</span><input name="password" type="password" autoComplete="new-password" minLength={12} maxLength={128} required
    aria-labelledby="password-name" aria-describedby="password-rules" />
    <span className="hint" id="password-rules">Kamida 12 ta belgi, katta va kichik harf, raqam va maxsus belgi.</span>
  </label>
}

export function UsersPage({ staff }: { staff: Staff }) {
  const orgs = useOrganizations()
  const query = useQuery({ queryKey: ['staff-data', 'users'], queryFn: ({ signal }) => get<Account[]>('/users', signal) })
  const [term, setTerm] = useState('')
  const filtered = query.data?.filter(user => matches(term, user.fullName, user.userName, roles[user.role], user.organizationName))
  const [editing, setEditing] = useState<Account | 'new'>()
  const [reset, setReset] = useState<Account>()
  const [saved, setSaved] = useState(false)
  return <>
    <header className="staff-page-header row-spread">
      <div><h1>Xodimlar</h1><p>Xodimlar, ruxsatlar va kirish ma’lumotlari</p></div>
      <button type="button" className="button primary" onClick={() => { setEditing('new'); setReset(undefined); setSaved(false) }}>
        <Plus size={20} aria-hidden="true" /> Xodim qo‘shish</button>
    </header>
    {editing && orgs.data && <AccountEditor key={editing === 'new' ? 'new' : editing.id} staff={staff}
      user={editing === 'new' ? undefined : editing} organizations={orgs.data} onClose={() => setEditing(undefined)} />}
    {orgs.isError && <Feedback>{errorText(orgs.error)} <button className="inline-button" onClick={() => void orgs.refetch()}>Qayta yuklash</button></Feedback>}
    {reset && <Editor key={reset.id} title={`${reset.fullName} uchun parolni yangilash`} onClose={() => setReset(undefined)}
      onSave={async (form) => { await write(`/users/${reset.id}/reset-password`, { password: form.get('password') }); setSaved(true) }}>
      <p>Yangi parol saqlanganda avvalgi sessiyalar bekor qilinadi.</p><PasswordField />
    </Editor>}
    {saved && <p className="success-text" role="status">Parol yangilandi.</p>}
    <div className="staff-card directory">
      <DirectorySearch value={term} onChange={setTerm} />
      {query.isError ? <Feedback>{errorText(query.error)} <button className="inline-button" onClick={() => void query.refetch()}>Qayta yuklash</button></Feedback>
        : !query.data || !filtered ? <Loading /> : !filtered.length ? <Empty title="Xodimlar topilmadi" /> :
        <ul>
          <li className="directory-header" aria-hidden="true"><span>Xodim</span><span>Holat</span><span>Tashkilot</span></li>
          {filtered.map((user) => {
            const canEdit = user.id !== staff.id && orgs.data &&
              allowedRoles(staff, orgs.data.find((org) => org.id === user.organizationId)).includes(user.role)
            return <li key={user.id}>
              <span className="avatar" aria-hidden="true">{user.fullName.charAt(0)}</span>
              <div className="directory-name"><strong>{user.fullName}</strong><span>{user.userName} · {roles[user.role]}</span></div>
              <span className={user.isActive ? 'active-state' : 'inactive-state'}>{user.isActive ? 'Faol' : 'Nofaol'}</span>
              <span className="directory-visibility">{user.organizationName ?? 'Global boshqaruv'}</span>
              {canEdit && <div className="button-row">
                <button type="button" className="button secondary" aria-label={`${user.fullName} hisobini tahrirlash`} onClick={() => {
                  setEditing(user); setReset(undefined); setSaved(false)
                }}><Pencil size={16} aria-hidden="true" /> Tahrirlash</button>
                <button type="button" className="button secondary" aria-label={`${user.fullName} parolini yangilash`} onClick={() => {
                  setEditing(undefined); setReset(user); setSaved(false)
                }}><KeyRound size={16} aria-hidden="true" /> Parol</button>
              </div>}
            </li>
          })}
        </ul>}
    </div>
  </>
}
