import { useEffect, useState } from 'react'
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Building2, ClipboardList, LayoutDashboard, LogOut, Menu, Users, X } from 'lucide-react'
import { Navigate, NavLink, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { Brand, Empty, Feedback, Loading } from '../../components/ui'
import { errorText, get, write, ApiError } from '../../lib/api'
import { roles } from '../../i18n/uz'
import type { Staff as StaffUser } from '../../lib/types'
import { Dashboard, AppealList } from './Dashboard'
import { AppealDetail } from './AppealDetail'
import { Organizations, UsersPage } from './Management'
import '../../styles/staff.css'

function useUpdates(enabled: boolean, userId?: string) {
  const client = useQueryClient()
  useEffect(() => {
    if (!enabled) return
    let disposed = false
    let retry: number
    const refresh = () => void client.invalidateQueries({ queryKey: ['staff-data'] })
    const hub = new HubConnectionBuilder().withUrl('/hubs/appeals')
      .configureLogging(LogLevel.None).withAutomaticReconnect([0, 1000, 3000, 10_000]).build()
    const start = async () => {
      try { await hub.start(); if (!disposed) refresh() }
      catch { if (!disposed) retry = window.setTimeout(start, 12_000) }
    }
    hub.on('AppealChanged', refresh)
    hub.on('SessionChanged', () => {
      void client.invalidateQueries({ queryKey: ['staff-session'] })
      void hub.stop()
    })
    hub.onreconnected(refresh)
    hub.onclose(() => { if (!disposed) retry = window.setTimeout(start, 12_000) })
    void start()
    return () => {
      disposed = true
      window.clearTimeout(retry)
      void hub.stop()
    }
  }, [enabled, userId, client])
}

export const refreshInterval = 30_000

export default function Staff() {
  const client = useQueryClient()
  const navigate = useNavigate()
  const location = useLocation()
  const session = useQuery({
    queryKey: ['staff-session'], queryFn: ({ signal }) => get<StaffUser>('/auth/me', signal),
    staleTime: 0, refetchInterval: refreshInterval, refetchOnWindowFocus: 'always',
  })
  const staff = session.data
  const expired = session.error instanceof ApiError && session.error.status === 401
  const [menuAt, setMenuAt] = useState<string>()
  const open = menuAt === location.pathname
  const [error, setError] = useState('')
  const [signingOut, setSigningOut] = useState(false)
  useUpdates(Boolean(staff && !expired), staff?.id)

  useEffect(() => {
    if (expired) client.removeQueries({ queryKey: ['staff-data'] })
  }, [expired, client])

  async function logout() {
    if (signingOut) return
    setSigningOut(true)
    try {
      await write('/auth/logout')
      client.clear()
      navigate('/login', { replace: true })
    } catch (failure) { setError(errorText(failure)) }
    finally { setSigningOut(false) }
  }

  if (expired) return <Navigate to="/login" replace />
  if (!staff) return session.isError
    ? <div className="narrow"><Feedback>{errorText(session.error)} <button className="inline-button" onClick={() => void session.refetch()}>Qayta yuklash</button></Feedback></div>
    : <Loading />

  return <div className="staff-shell" onKeyDown={event => {
    if (open && event.key === 'Escape') {
      setMenuAt(undefined)
      document.querySelector<HTMLButtonElement>('.staff-menu')?.focus()
    }
  }}>
    <a className="skip-link" href="#main-content">Asosiy mazmunga o‘tish</a>
    <header className="staff-header">
      <div className="site-width staff-bar">
        <Brand staff />
        <button className="button secondary staff-menu" type="button" aria-expanded={open} aria-controls="staff-navigation"
          onClick={() => setMenuAt(open ? undefined : location.pathname)}>
          {open ? <X size={20} aria-hidden="true" /> : <Menu size={20} aria-hidden="true" />} Menyu
        </button>
        <nav aria-label="Xodimlar menyusi" id="staff-navigation" className={open ? 'menu-open' : ''}>
          <NavLink to="/staff/dashboard" onClick={() => setMenuAt(undefined)}><LayoutDashboard size={19} aria-hidden="true" /> Umumiy ko‘rinish</NavLink>
          <NavLink to="/staff/appeals" onClick={() => setMenuAt(undefined)}><ClipboardList size={19} aria-hidden="true" /> Murojaatlar</NavLink>
          {staff.canManageOrganizations && <NavLink to="/staff/organizations" onClick={() => setMenuAt(undefined)}><Building2 size={19} aria-hidden="true" /> Tashkilotlar</NavLink>}
          {staff.canManageUsers && <NavLink to="/staff/users" onClick={() => setMenuAt(undefined)}><Users size={19} aria-hidden="true" /> Xodimlar</NavLink>}
          <button type="button" className="mobile-signout" disabled={signingOut} onClick={() => void logout()}><LogOut size={19} aria-hidden="true" /> Chiqish</button>
        </nav>
        <div className="staff-profile">
          <span className="avatar" aria-hidden="true">{staff.fullName.charAt(0)}</span>
          <div><strong>{staff.fullName}</strong>
            <p>{roles[staff.role]}</p>
            <p>{staff.organizationName ?? 'XalqOvozi boshqaruvi'}</p>
          </div>
          <button className="staff-signout" type="button" title="Chiqish" aria-label="Chiqish" disabled={signingOut} onClick={() => void logout()}>
            <LogOut size={20} aria-hidden="true" />
          </button>
        </div>
      </div>
    </header>
    <main id="main-content" className="site-width staff-main" tabIndex={-1}>
      {error && <Feedback>{error}</Feedback>}
      <Routes>
        <Route index element={<Navigate to="dashboard" replace />} />
        <Route path="dashboard" element={<Dashboard staff={staff} />} />
        <Route path="appeals" element={<AppealList />} />
        <Route path="appeals/:id" element={<AppealDetail />} />
        <Route path="organizations" element={staff.canManageOrganizations ? <Organizations /> : <Empty title="Ruxsat yo‘q" />} />
        <Route path="users" element={staff.canManageUsers ? <UsersPage staff={staff} /> : <Empty title="Ruxsat yo‘q" />} />
        <Route path="*" element={<Empty title="Sahifa topilmadi" />} />
      </Routes>
    </main>
  </div>
}
