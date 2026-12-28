export type JobStatus = 'queued' | 'submitting' | 'captured' | 'spooled' | 'cancelled' | 'unconfirmed'

export interface PrintReceipt {
  ok: true
  id: string
  status: JobStatus
  copies: number
  /** Unix time in milliseconds. */
  created: number
  updated: number
}

export interface PrintClient {
  /** Opens a session if this browser is remembered. Resolves to its expiration, or null if a code is needed. */
  connect(): Promise<number | null>
  /** Resolves to the session expiration in milliseconds since the Unix epoch. */
  pair(code: string, options?: {
    /** Keep this browser paired after a reload. Needs IndexedDB and a secure page. */
    remember?: boolean
  }): Promise<number>
  /** Removes this browser from the bridge and deletes its key. */
  forget(): Promise<void>
  submit(pdf: Blob | ArrayBuffer | Uint8Array, options: {
    /** Stable key for this logical request. Use a new one for a deliberate reprint. */
    key: string
    copies?: number
    captureOnly?: boolean
  }): Promise<PrintReceipt>
  status(id: string): Promise<PrintReceipt>
  cancel(id: string): Promise<PrintReceipt>
}

export function createPrintClient(port?: number): PrintClient
