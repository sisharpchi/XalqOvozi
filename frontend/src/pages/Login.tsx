import { useState, type FormEvent } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Eye, EyeOff, LockKeyhole } from 'lucide-react'
import { useNavigate } from 'react-router-dom'
import { BackLink, Feedback } from '../components/ui'
import { errorText, write } from '../lib/api'
import type { Staff } from '../lib/types'

export function Login() {
  const navigate = useNavigate()
  const client = useQueryClient()
  const [show, setShow] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  async function signIn(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const form = new FormData(event.currentTarget)
    setBusy(true)
    setError('')
    try {
      const staff = await write<Staff>('/auth/login', { userName: form.get('userName'), password: form.get('password') })
      client.clear()
      client.setQueryData(['staff-session'], staff)
      navigate('/staff/dashboard', { replace: true })
    } catch (failure) {
      setError(errorText(failure))
    } finally { setBusy(false) }
  }

  return <div className="narrow login-page">
    <BackLink />
    <section className="form-card">
      <div className="form-intro">
        <span className="section-icon"><LockKeyhole size={24} aria-hidden="true" /></span>
        <h1>Xodimlar uchun kirish</h1>
        <p className="lede">Tashkilotingiz bergan login va paroldan foydalaning.</p>
      </div>
      <form className="form-stack" onSubmit={signIn}>
        <label>Login<input name="userName" autoComplete="username" maxLength={64} required /></label>
        <label htmlFor="staff-password">Parol</label>
        <div className="password-field">
          <input id="staff-password" name="password" type={show ? 'text' : 'password'} autoComplete="current-password" maxLength={128} required />
          <button className="icon-button" type="button" aria-label={show ? 'Parolni yashirish' : 'Parolni ko‘rsatish'} onClick={() => setShow(!show)}>
            {show ? <EyeOff size={20} aria-hidden="true" /> : <Eye size={20} aria-hidden="true" />}
          </button>
        </div>
        {error && <Feedback>{error}</Feedback>}
        <button className="button primary full" disabled={busy}>{busy ? 'Kirilmoqda…' : 'Kirish'}</button>
      </form>
    </section>
  </div>
}
