import { useEffect, useRef, useState } from 'react'
import { FileUp, Mic, RotateCcw, Square, Video } from 'lucide-react'
import { Feedback, MediaPlayer } from '../../components/ui'
import type { MediaType } from '../../lib/types'
import { clock, extension, limits, mimeFor } from './media'

export interface Recording { file: Blob; name: string }
interface Props {
  type: MediaType; recording?: Recording; url?: string
  onType: (type: MediaType) => void
  onRecording: (recording?: Recording) => void
  onActive: (active: boolean) => void
}

function permissionMessage(error: unknown) {
  if (error instanceof DOMException) {
    if (error.name === 'NotAllowedError' || error.name === 'SecurityError')
      return 'Kamera yoki mikrofonga ruxsat berilmadi. Brauzer sozlamalarida ruxsat bering yoki tayyor fayl tanlang.'
    if (error.name === 'NotFoundError' || error.name === 'NotReadableError')
      return 'Kamera yoki mikrofon topilmadi yoki boshqa dasturda band. Tayyor fayl tanlashingiz mumkin.'
  }
  return 'Yozishni boshlab bo‘lmadi. Qurilmani tekshiring yoki tayyor fayl tanlang.'
}

export function Recorder({ type, recording, url, onType, onRecording, onActive }: Props) {
  const [phase, setPhase] = useState<'idle' | 'requesting' | 'recording' | 'stopping'>('idle')
  const [seconds, setSeconds] = useState(0)
  const [error, setError] = useState('')
  const stream = useRef<MediaStream | null>(null)
  const recorder = useRef<MediaRecorder | null>(null)
  const generation = useRef(0)
  const timer = useRef<number | undefined>(undefined)
  const preview = useRef<HTMLVideoElement | null>(null)
  const locked = phase !== 'idle'

  function release() {
    window.clearInterval(timer.current)
    stream.current?.getTracks().forEach((track) => track.stop())
    stream.current = null
    if (preview.current) preview.current.srcObject = null
  }

  useEffect(() => () => {
    generation.current++
    if (recorder.current?.state === 'recording') recorder.current.stop()
    release()
  }, [])

  function cancel() {
    generation.current++
    if (recorder.current?.state === 'recording') recorder.current.stop()
    release()
    setPhase('idle')
    onActive(false)
  }

  async function start() {
    setError('')
    if (!window.isSecureContext || !navigator.mediaDevices?.getUserMedia || !window.MediaRecorder) {
      setError(!window.isSecureContext
        ? 'Kamera va mikrofon uchun xavfsiz HTTPS manzilini oching yoki tayyor fayl tanlang.'
        : 'Bu brauzer yozishni qo‘llamaydi. Tayyor fayl tanlang.')
      return
    }

    const attempt = ++generation.current
    setPhase('requesting')
    onActive(true)
    try {
      const input = await navigator.mediaDevices.getUserMedia({
        audio: true,
        video: type === 'Video' ? { facingMode: { ideal: 'user' }, width: { ideal: 1280 }, height: { ideal: 720 } } : false,
      })
      if (attempt !== generation.current) {
        input.getTracks().forEach((track) => track.stop())
        return
      }
      stream.current = input
      if (preview.current && type === 'Video') preview.current.srcObject = input
      const mimeType = mimeFor(type)
      const writer = new MediaRecorder(input, {
        ...(mimeType ? { mimeType } : {}),
        audioBitsPerSecond: 64_000,
        ...(type === 'Video' ? { videoBitsPerSecond: 1_500_000 } : {}),
      })
      recorder.current = writer
      const chunks: Blob[] = []
      let bytes = 0
      let invalid = false
      const end = () => {
        if (writer.state !== 'recording') return
        setPhase('stopping')
        writer.stop()
        release()
      }
      writer.ondataavailable = (event) => {
        if (attempt !== generation.current || event.data.size === 0) return
        bytes += event.data.size
        if (bytes > limits[type].bytes) {
          invalid = true
          end()
        } else chunks.push(event.data)
      }
      writer.onerror = () => {
        if (attempt !== generation.current) return
        cancel()
        setError('Yozuv uzildi. Qayta yozing yoki tayyor fayl tanlang.')
      }
      writer.onstop = () => {
        if (attempt !== generation.current) return
        release()
        setPhase('idle')
        onActive(false)
        const mime = chunks.find((part) => part.type)?.type || writer.mimeType
        const blob = new Blob(chunks, { type: mime })
        if (invalid || !blob.size) {
          setError(invalid ? 'Yozuv hajmi chegaradan oshdi. Qisqaroq yozuv tayyorlang.' : 'Yozuv bo‘sh. Qayta urinib ko‘ring.')
          return
        }
        onRecording({ file: blob, name: `murojaat.${extension(blob.type)}` })
      }

      for (const track of input.getTracks()) track.addEventListener('ended', end, { once: true })
      writer.start(500)
      setSeconds(0)
      setPhase('recording')
      const started = performance.now()
      timer.current = window.setInterval(() => {
        const elapsed = Math.floor((performance.now() - started) / 1000)
        setSeconds(Math.min(elapsed, limits[type].seconds))
        if (elapsed >= limits[type].seconds || bytes >= limits[type].bytes * 0.95) end()
      }, 200)
    } catch (failure) {
      if (attempt !== generation.current) return
      cancel()
      setError(permissionMessage(failure))
    }
  }

  function fileSelected(file?: File) {
    if (!file) return
    const ext = file.name.toLowerCase().split('.').at(-1)
    const extensions = type === 'Audio' ? ['webm', 'm4a', 'mp4', 'ogg', 'wav', 'mp3'] : ['webm', 'mp4']
    if (!file.size || file.size > limits[type].bytes) {
      setError('Fayl bo‘sh yoki juda katta. Boshqa faylni tanlang.')
      return
    }
    if (!extensions.includes(ext || '') && !file.type.startsWith(type.toLowerCase() + '/')) {
      setError('Tanlangan yozuv turiga mos faylni tanlang.')
      return
    }
    setError('')
    onRecording({ file, name: file.name })
  }

  return <>
    <div className="choice-row" role="group" aria-label="Yozuv turi">
      {([['Audio', Mic, 'Ovozli'], ['Video', Video, 'Video']] as const).map(([value, Icon, label]) =>
        <button type="button" className="choice-button" aria-pressed={type === value} key={value} disabled={locked}
          onClick={() => { if (type !== value) { setError(''); onType(value) } }}>
          <Icon size={22} aria-hidden="true" />{label}
        </button>)}
    </div>
    {type === 'Video' && <video className="media-player" ref={preview} autoPlay muted playsInline hidden={!locked} aria-label="Kamera ko‘rinishi" />}
    {recording && url
      ? <>
        <MediaPlayer type={type} src={url} label="Yozuvni tekshirish" live />
        <button type="button" className="button secondary" onClick={() => onRecording()}><RotateCcw size={19} aria-hidden="true" /> Qayta yozish</button>
      </>
      : <div className="record-zone">
          {phase === 'recording' || phase === 'stopping' ? <>
            <div className="timer" aria-label="Yozuv davomiyligi"><span className="record-dot" />{clock(seconds)}</div>
            <button type="button" className="button danger" disabled={phase === 'stopping'} onClick={() => {
              setPhase('stopping')
              if (recorder.current?.state === 'recording') recorder.current.stop()
              release()
            }}><Square size={18} aria-hidden="true" /> Yozishni yakunlash</button>
          </> : phase === 'requesting' ? <>
            <p role="status">Qurilmaga ruxsat so‘ralmoqda…</p>
            <button type="button" className="button secondary" onClick={cancel}>Bekor qilish</button>
          </> : <>
            <span className="record-icon">{type === 'Audio' ? <Mic aria-hidden="true" size={29} /> : <Video aria-hidden="true" size={29} />}</span>
            <button type="button" className="button primary" onClick={() => void start()}>Yozishni boshlash</button>
            <span className="hint">{limits[type].label}</span>
          </>}
        </div>}
    {!locked && <label className="upload-choice">
      <FileUp size={20} aria-hidden="true" /> Tayyor faylni yuklash
      <input type="file" aria-label="Tayyor faylni yuklash" accept={limits[type].accept} onChange={(event) => {
        fileSelected(event.currentTarget.files?.[0])
        event.currentTarget.value = ''
      }} />
    </label>}
    {error && <Feedback>{error}</Feedback>}
  </>
}
