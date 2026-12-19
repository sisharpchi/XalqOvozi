export const statuses = {
  PendingRouting: 'Saralashda',
  New: 'Yangi',
  Accepted: 'Qabul qilingan',
  InProgress: 'Jarayonda',
  Responded: 'Javob berilgan',
  Closed: 'Yakunlangan',
} as const

export const roles = {
  SuperAdmin: 'Bosh administrator',
  HokimlikAdmin: 'Hokimlik administratori',
  HokimlikOperator: 'Hokimlik operatori',
  OrganizationAdmin: 'Tashkilot administratori',
  OrganizationEmployee: 'Tashkilot xodimi',
} as const

export const actions = {
  Route: 'Yo‘naltirish',
  Accept: 'Qabul qilish',
  Assign: 'Mas’ul belgilash',
  Start: 'Ishni boshlash',
  Reply: 'Javob e’lon qilish',
  Close: 'Yakunlash',
  Reopen: 'Qayta ochish',
} as const

export const historyLabels = {
  Created: 'Murojaat yaratildi',
  Routed: 'Yo‘naltirildi',
  Accepted: 'Qabul qilindi',
  Assigned: 'Mas’ul belgilandi',
  Started: 'Ish boshlandi',
  Responded: 'Javob e’lon qilindi',
  Closed: 'Yakunlandi',
  Reopened: 'Qayta ochildi',
} as const

export const networkError = 'Ulanishda muammo yuz berdi. Internetni tekshirib, qayta urinib ko‘ring.'
export const triage = 'Bilmayman / hokimlik tekshirsin'
export const pendingRecipient = 'Hokimlik saralashi'
const dates = new Intl.DateTimeFormat('uz-Latn', {
  day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23', timeZone: 'Asia/Tashkent',
})
export const formatDate = (value?: string | null) => value ? dates.format(new Date(value)) : '—'
