import * as signalR from '@microsoft/signalr'
import { apiBase, getCsrfRequestHeaders } from '../components/api'
import type { LiveRealtimeSnapshot } from './liveRealtime'

export type LiveRealtimeEnvelope = {
  eventId?: string
  type?: string
  reason?: string
  tsUtc?: string
  runId?: string | null
  lineId?: string | null
  snapshot?: LiveRealtimeSnapshot
}

export type LiveSignalRConnection = signalR.HubConnection

export async function buildLiveSignalRConnection(token: string, lineId?: string | null): Promise<LiveSignalRConnection> {
  const url = `${apiBase()}/live/hub`
  const csrfHeaders = await getCsrfRequestHeaders()
  const builder = new signalR.HubConnectionBuilder()
    .withUrl(url, {
      accessTokenFactory: () => token,
      headers: csrfHeaders,
      withCredentials: true,
      skipNegotiation: false,
    })
    .withAutomaticReconnect([0, 1000, 3000, 5000, 10000])
    .configureLogging(signalR.LogLevel.Warning)

  const connection = builder.build()

  connection.onreconnected(async () => {
    await joinLiveLine(connection, lineId)
  })

  return connection
}

export async function joinLiveLine(connection: LiveSignalRConnection, lineId?: string | null): Promise<void> {
  if (connection.state !== signalR.HubConnectionState.Connected) return
  await connection.invoke('JoinLine', lineId && lineId.trim() ? lineId.trim() : null)
}

export function signalREnvelopeToSnapshot(envelope: LiveRealtimeEnvelope | LiveRealtimeSnapshot): LiveRealtimeSnapshot | null {
  const maybeEnvelope = envelope as LiveRealtimeEnvelope
  if (maybeEnvelope?.snapshot) {
    const snapshot = maybeEnvelope.snapshot
    if (maybeEnvelope.eventId && !snapshot.lastEventId) snapshot.lastEventId = maybeEnvelope.eventId
    if (maybeEnvelope.lineId && !snapshot.lineId) snapshot.lineId = maybeEnvelope.lineId
    return snapshot
  }

  const maybeSnapshot = envelope as LiveRealtimeSnapshot
  return typeof maybeSnapshot?.running === 'boolean' ? maybeSnapshot : null
}
