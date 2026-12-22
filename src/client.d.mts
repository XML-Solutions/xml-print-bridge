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
  /** Resolves to the session expiration in milliseconds since the Unix epoch. */
  pair(code: string): Promise<number>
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
