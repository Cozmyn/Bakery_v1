#!/usr/bin/env python3
"""Market Phase 3 acquisition ingest load test.
Generates normalized Edge ingest batches; does not generate raw point clouds or continuous images.
"""
import argparse, json, math, random, time, uuid, urllib.request
from datetime import datetime, timezone

parser = argparse.ArgumentParser()
parser.add_argument('--url', required=True, help='Backend ingest URL, e.g. https://host/acquisition/ingest/batch')
parser.add_argument('--api-key', required=True)
parser.add_argument('--rate-pieces-per-sec', type=int, default=200)
parser.add_argument('--duration-sec', type=int, default=60)
parser.add_argument('--batch-size', type=int, default=250)
parser.add_argument('--run-id', default=str(uuid.uuid4()))
args = parser.parse_args()

def iso(): return datetime.now(timezone.utc).isoformat().replace('+00:00', 'Z')
def metric(piece_idx, device):
    expected = 840
    valid = random.randint(823, 840)
    return {
        'runId': args.run_id, 'pieceUid': f'load-{piece_idx:09d}', 'pieceSeqIndex': piece_idx, 'deviceKey': device,
        'cameraId': f'{device}-load', 'encoderId': 'ENC_' + device.split('_')[0][-1] if device.startswith('P') else 'ENC_VIS',
        'measuredLengthMm': 420.0, 'targetYStepMm': 0.5, 'readFrameBufferCount': 1 + expected // 600,
        'readProfileCount': expected, 'expectedProfileCount': expected, 'validProfileCount': valid,
        'invalidProfileCount': expected-valid, 'missingProfileCount': max(expected-valid, 0),
        'profileFidelityPct': round(min(100.0, valid/expected*100.0), 2),
        'actualOverExpectedPct': 100.0, 'effectiveYStepMm': round(420.0/max(valid-1,1), 3),
        'detailFidelityGrade': 'A' if valid/expected >= 0.98 else 'B', 'droppedFrameCount': 0,
        'missedTriggerCount': 0, 'qualityFlagsJson': '[]', 'tsUtc': iso()
    }

def post(batch):
    data = json.dumps(batch).encode('utf-8')
    req = urllib.request.Request(args.url, data=data, method='POST', headers={
        'Content-Type':'application/json', 'X-Edge-Ingest-Key': args.api_key
    })
    with urllib.request.urlopen(req, timeout=15) as resp:
        return resp.status, resp.read().decode('utf-8', errors='replace')

sent = 0; failed = 0; start = time.time(); next_piece = 0
while time.time() - start < args.duration_sec:
    batch_metrics=[]
    piece_count = max(1, args.batch_size // 3)
    for _ in range(piece_count):
        next_piece += 1
        for d in ('P1_RULER','P2_RULER','P3_RULER'):
            batch_metrics.append(metric(next_piece, d))
    payload = {'batchId': str(uuid.uuid4()), 'edgeNodeId':'load-test', 'publishedAtUtc': iso(), 'sourceMode':'REAL_HARDWARE', 'pieceAcquisitionMetrics': batch_metrics}
    try:
        post(payload); sent += len(batch_metrics)
    except Exception as exc:
        failed += 1; print('POST failed:', exc)
    target_elapsed = next_piece / max(1,args.rate_pieces_per_sec)
    actual_elapsed = time.time() - start
    if target_elapsed > actual_elapsed: time.sleep(target_elapsed - actual_elapsed)
print(json.dumps({'sentMetricRows': sent, 'failedBatches': failed, 'durationSec': round(time.time()-start,2), 'runId': args.run_id}, indent=2))
if failed: raise SystemExit(1)
