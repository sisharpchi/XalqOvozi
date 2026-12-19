import type { MediaType } from '../../lib/types'

export const limits = {
  Audio: { seconds: 180, bytes: 15 * 1024 * 1024, label: '3 daqiqa · 15 MB gacha', accept: 'audio/*,.webm,.m4a,.ogg,.wav,.mp3' },
  Video: { seconds: 120, bytes: 50 * 1024 * 1024, label: '2 daqiqa · 50 MB gacha', accept: 'video/*,.webm,.mp4' },
}

const formats = {
  Audio: ['audio/webm;codecs=opus', 'audio/mp4;codecs=mp4a.40.2', 'audio/mp4', 'audio/ogg;codecs=opus'],
  Video: ['video/webm;codecs=vp8,opus', 'video/mp4;codecs=avc1.42E01E,mp4a.40.2', 'video/mp4', 'video/webm'],
}

export function mimeFor(type: MediaType) {
  return formats[type].find((mime) => MediaRecorder.isTypeSupported(mime))
}

export function extension(mime: string) {
  switch (mime.split(';')[0]) {
    case 'audio/mp4': return 'm4a'
    case 'video/mp4': return 'mp4'
    case 'audio/ogg': return 'ogg'
    case 'audio/wav': return 'wav'
    case 'audio/mpeg': return 'mp3'
    case 'audio/webm':
    case 'video/webm': return 'webm'
    default: return 'media'
  }
}

export function normalizePhone(value: string) {
  const digits = value.replace(/[ ()-]/g, '')
  if (/^\d{9}$/.test(digits)) return '+998' + digits
  if (/^998\d{9}$/.test(digits)) return '+' + digits
  return /^\+998\d{9}$/.test(digits) ? digits : undefined
}

export function secret() {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) => byte.toString(16).padStart(2, '0')).join('')
}

export function clock(seconds: number) {
  return `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`
}
