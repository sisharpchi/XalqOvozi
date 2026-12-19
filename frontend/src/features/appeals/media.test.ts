import { describe, expect, it } from 'vitest'
import { clock, extension, normalizePhone, secret } from './media'

describe('citizen submission input', () => {
  it.each(['+998 90 123-45-67', '998901234567', '901234567'])('normalizes %s', (value) => {
    expect(normalizePhone(value)).toBe('+998901234567')
  })
  it.each(['+99890123456', '9989012345670', '+99890123a567', '+123901234567'])('rejects %s', (value) => {
    expect(normalizePhone(value)).toBeUndefined()
  })
  it('retains the real container and formats a recording timer', () => {
    expect(extension('audio/webm;codecs=opus')).toBe('webm')
    expect(extension('audio/mp4;codecs=mp4a.40.2')).toBe('m4a')
    expect(extension('video/mp4')).toBe('mp4')
    expect(clock(65)).toBe('01:05')
  })
  it('uses independently generated 128-bit secrets', () => {
    const key = secret()
    expect(key).toMatch(/^[a-f0-9]{32}$/)
    expect(secret()).not.toBe(key)
  })
})
