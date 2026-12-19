import { ArrowRight, ClipboardList, Fingerprint, LockKeyhole, Mic, Send, ShieldCheck } from 'lucide-react'
import { Link } from 'react-router-dom'

const steps = [
  { Icon: ClipboardList, label: 'Ma’lumot kiriting', description: 'Ism, telefon va qabul qiluvchi tashkilot.' },
  { Icon: Mic, label: 'Xabaringizni yozing', description: 'Ovozli xabar yoki video yozuv.' },
  { Icon: Fingerprint, label: 'Maxfiy kodni saqlang', description: 'Kod bilan murojaatingiz holatini kuzating.' },
]

export function Home() {
  return <div className="site-width home">
    <section className="home-grid" aria-labelledby="home-title">
      <div className="home-intro">
        <h1 id="home-title">Sizni eshitamiz!</h1>
        <p className="hero-copy">Murojaatingizni ovozli xabar yoki video orqali kerakli tashkilotga yuboring.</p>
        <div className="hero-actions">
          <Link className="button primary hero-button" to="/appeal/new"><Mic aria-hidden="true" size={22} /><span>Murojaat yuborish</span><ArrowRight className="action-arrow" aria-hidden="true" size={20} /></Link>
          <Link className="button secondary hero-button" to="/login"><LockKeyhole aria-hidden="true" size={20} /><span>Xodimlar uchun kirish</span></Link>
        </div>
        <Link className="track-link" to="/track"><Send aria-hidden="true" size={18} /> Murojaat holatini tekshirish <ArrowRight aria-hidden="true" size={17} /></Link>
      </div>
      <aside className="home-guide" aria-labelledby="guide-title">
        <h2 id="guide-title">Murojaat yuborish tartibi</h2>
        <ol>
          {steps.map(({ Icon, label, description }) => <li key={label}>
            <span className="guide-icon"><Icon aria-hidden="true" size={22} /></span>
            <div><strong>{label}</strong><p>{description}</p></div>
          </li>)}
        </ol>
      </aside>
    </section>
    <div className="trust-line">
      <ShieldCheck size={22} aria-hidden="true" />
      <p>Ro‘yxatdan o‘tish shart emas. Yozuvingizni faqat vakolatli xodimlar ko‘ra oladi.</p>
    </div>
  </div>
}
