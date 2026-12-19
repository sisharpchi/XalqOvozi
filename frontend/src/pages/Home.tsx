import { ArrowRight, AudioLines, ClipboardList, KeyRound, Mic, Search, ShieldCheck } from 'lucide-react'
import { Link } from 'react-router-dom'

const steps = [
  { Icon: ClipboardList, label: 'Ma’lumot kiriting', description: 'Ism, telefon va qabul qiluvchi tashkilot.' },
  { Icon: Mic, label: 'Xabaringizni yozing', description: 'Ovozli xabar yoki video yozuv.' },
  { Icon: KeyRound, label: 'Maxfiy kodni saqlang', description: 'Kod bilan murojaatingiz holatini kuzating.' },
]

export function Home() {
  return <>
    <section className="hero" aria-labelledby="home-title">
      <div className="hero-art" aria-hidden="true" />
      <div className="site-width home-intro">
        <p className="eyebrow"><AudioLines size={24} aria-hidden="true" /> Murojaatlar portali</p>
        <h1 id="home-title">Sizni <span>eshitamiz!</span></h1>
        <p className="hero-copy">Murojaatingizni ovozli xabar yoki video orqali kerakli tashkilotga yuboring.</p>
        <div className="hero-actions">
          <Link className="button primary" to="/appeal/new"><Mic aria-hidden="true" /> Murojaat yuborish <ArrowRight size={20} aria-hidden="true" /></Link>
          <Link className="button secondary" to="/track"><Search aria-hidden="true" size={20} /> Murojaat holatini tekshirish</Link>
        </div>
        <div className="trust-line">
          <ShieldCheck size={20} aria-hidden="true" />
          <p>Ro‘yxatdan o‘tish shart emas. Yozuvingizni faqat vakolatli xodimlar ko‘ra oladi.</p>
        </div>
      </div>
    </section>
    <section className="site-width home-guide" aria-labelledby="guide-title">
      <h2 id="guide-title">Murojaat yuborish tartibi</h2>
      <ol>
        {steps.map(({ Icon, label, description }, index) => <li key={label}>
          <span className="guide-icon" aria-hidden="true"><Icon size={30} /><b>{index + 1}</b></span>
          <div><h3>{label}</h3><p>{description}</p></div>
        </li>)}
      </ol>
    </section>
  </>
}
