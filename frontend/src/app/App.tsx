import { lazy, Suspense, useEffect, useRef } from 'react'
import { Globe2 } from 'lucide-react'
import { Link, Outlet, Route, Routes, useLocation } from 'react-router-dom'
import { Brand, Empty, Loading } from '../components/ui'
import { Home } from '../pages/Home'
import { Submit } from '../pages/Submit'
import { Track } from '../pages/Track'
import { Login } from '../pages/Login'

const Staff = lazy(() => import('../pages/staff/Staff'))

function PublicLayout() {
  return <div className="public-shell">
    <a className="skip-link" href="#main-content">Asosiy mazmunga o‘tish</a>
    <header className="public-header">
      <div className="site-width public-header-inner">
        <Brand />
        <span className="language"><Globe2 aria-hidden="true" size={18} />O‘zbekcha</span>
      </div>
    </header>
    <main id="main-content" className="public-main" tabIndex={-1}><Outlet /></main>
    <footer className="public-footer">
      <div className="site-width footer-inner">
        <span>XalqOvozi · Murojaatlar portali</span>
        <span>Namoyish uchun · Faqat to‘qima ma’lumotlardan foydalaning</span>
      </div>
    </footer>
  </div>
}

export function App() {
  const { pathname } = useLocation()
  const previousPath = useRef(pathname)
  useEffect(() => {
    window.scrollTo(0, 0)
    if (previousPath.current !== pathname && !document.activeElement?.closest('main')) {
      document.getElementById('main-content')?.focus({ preventScroll: true })
    }
    previousPath.current = pathname
  }, [pathname])

  return <Routes>
    <Route element={<PublicLayout />}>
      <Route index element={<Home />} />
      <Route path="appeal/new" element={<Submit />} />
      <Route path="track" element={<Track />} />
      <Route path="login" element={<Login />} />
      <Route path="*" element={<div className="narrow"><Empty title="Sahifa topilmadi"><Link to="/">Bosh sahifaga qaytish</Link></Empty></div>} />
    </Route>
    <Route path="staff/*" element={<Suspense fallback={<Loading />}><Staff /></Suspense>} />
  </Routes>
}
