import type { actions, historyLabels, roles, statuses } from '../i18n/uz'

export type Status = keyof typeof statuses
export type Role = keyof typeof roles
export type Action = keyof typeof actions
export type MediaType = 'Audio' | 'Video'
export type OrganizationType = 'Hokimlik' | 'Organization'
export interface Recipient { id: string; name: string; type: OrganizationType }
export interface Organization extends Recipient { parentId?: string; isActive: boolean; isPublic: boolean }
export interface Staff { id: string; userName: string; fullName: string; role: Role; organizationId?: string; organizationName?: string;
  isGlobal: boolean; isSupervisor: boolean; canManageOrganizations: boolean; canManageUsers: boolean }
export type Account = Pick<Staff, 'id' | 'userName' | 'fullName' | 'role' | 'organizationId' | 'organizationName'> & { isActive: boolean }
export interface Receipt { referenceNumber: string; status: Status; submittedAt: string; recipientName?: string }
export interface Reply { body: string; publishedAt: string }
export interface TrackingResult extends Receipt { routedAt?: string; respondedAt?: string; closedAt?: string;
  reply?: Reply; replyIsHistorical: boolean }
export interface Appeal {
  id: string; referenceNumber: string; fullName: string; phone: string; recipientName?: string; currentOrganizationId?: string;
  assigneeName?: string; mediaType: MediaType; status: Status; createdAt: string; firstRoutedAt?: string; lastRoutedAt?: string;
  deadlineAt: string; acceptedAt?: string; respondedAt?: string; closedAt?: string; isOverdue: boolean; version: number
}
export interface Detail { appeal: Appeal; requestedOrganizationName?: string; actions: Action[]; replies: Reply[];
  recipients: Recipient[]; assignees: Account[] }
export interface HistoryItem { id: string; action: keyof typeof historyLabels; fromStatus?: Status; toStatus: Status;
  actorName?: string; fromOrganizationName?: string; toOrganizationName?: string; assigneeName?: string;
  details?: string; previousDeadlineAt?: string; deadlineAt?: string; createdAt: string }
export interface Page<T> { items: T[]; total: number; pageNumber: number; pageSize: number }
export interface Dashboard {
  total: number; new: number; inProgress: number; closed: number; overdue: number; responded: number;
  organizations: { name?: string; count: number }[]
}
