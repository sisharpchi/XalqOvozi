import { useEffect, useState } from 'react'

const configured = Number(import.meta.env.VITE_KIOSK_IDLE_SECONDS)
const idleSeconds = Number.isFinite(configured) && configured >= 20 ? configured : 180

export function useKiosk(enabled: boolean, busy: boolean, reset: () => void) {
  const [warning, setWarning] = useState(false)
  useEffect(() => {
    if (!enabled || busy) return
    let warn: number
    let expire: number
    const clear = () => { window.clearTimeout(warn); window.clearTimeout(expire) }
    const activity = () => {
      clear()
      setWarning(false)
      warn = window.setTimeout(() => setWarning(true), (idleSeconds - 15) * 1000)
      expire = window.setTimeout(reset, idleSeconds * 1000)
    }
    window.addEventListener('pointerdown', activity)
    window.addEventListener('keydown', activity)
    activity()
    return () => {
      clear()
      window.removeEventListener('pointerdown', activity)
      window.removeEventListener('keydown', activity)
    }
  }, [enabled, busy, reset])
  return enabled && !busy && warning
}
