import { ArrowLeft, AudioLines, CircleAlert, LoaderCircle } from 'lucide-react'
import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { statuses } from '../i18n/uz'
import type { Status } from '../lib/types'

export function Brand({ staff = false }: { staff?: boolean }) {
  return <Link className="brand" to={staff ? '/staff/dashboard' : '/'} aria-label="XalqOvozi bosh sahifa">
    <span className="brand-mark"><AudioLines aria-hidden="true" size={24} strokeWidth={2.4} /></span>
    <span>Xalq<span className="brand-accent">Ovozi</span></span>
  </Link>
}

export function BackLink({ to = '/', label = 'Bosh sahifa' }: { to?: string; label?: string }) {
  return <Link to={to} className="back-link"><ArrowLeft aria-hidden="true" size={19} /> {label}</Link>
}

export function Feedback({ children }: { children: ReactNode }) {
  return <div className="feedback" role="alert"><CircleAlert aria-hidden="true" size={20} /><div>{children}</div></div>
}

export function Loading({ label = 'Yuklanmoqda…' }: { label?: string }) {
  return <div className="load-state" role="status"><LoaderCircle size={20} aria-hidden="true" /> {label}</div>
}

export function Empty({ title, children }: { title: string; children?: ReactNode }) {
  return <div className="empty"><strong>{title}</strong>{children && <p>{children}</p>}</div>
}

export function StatusBadge({ value }: { value: Status }) {
  return <span className={`status-badge status-${value}`}><span aria-hidden="true" />{statuses[value]}</span>
}

export function MediaPlayer({ type, src, label, live = false }: { type: 'Audio' | 'Video'; src: string; label: string; live?: boolean }) {
  const attrs = { src, controls: true, preload: 'metadata', 'aria-label': label } as const
  return type === 'Video'
    ? <video className="media-player" {...attrs} playsInline />
    : <div className="audio-player"><AudioLines size={32} aria-hidden="true" /><audio {...attrs} />
      {live && <span className="sr-only">Yozuvingizni tinglang</span>}</div>
}
