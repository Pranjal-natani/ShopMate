import { ExternalLink, RefreshCw } from 'lucide-react';
import { Link } from 'react-router-dom';
import { InlineAlert } from '@/components/feedback/States';
import { Button } from '@/components/ui/button';

/**
 * Shown when a sale or payment request failed without a clear answer (no response, timeout, server error) or the
 * server reported that an earlier attempt was already recorded. The Idempotency-Key stays pinned until the user
 * either retries (safe: never recorded twice) or confirms it was not recorded and starts over.
 */
export function UncertainOutcomeAlert({
  kind,
  reason,
  alreadyRecorded,
  checkHref,
  retrying,
  onRetry,
  onStartOver,
}: {
  kind: 'sale' | 'payment';
  reason: string;
  alreadyRecorded: boolean;
  checkHref: string;
  retrying: boolean;
  onRetry: () => void;
  onStartOver: () => void;
}) {
  return (
    <InlineAlert variant="warning" title={alreadyRecorded ? `Your earlier ${kind} was already recorded` : `We could not confirm whether the ${kind} was recorded`}>
      <div className="space-y-2">
        {alreadyRecorded ? (
          <p>The first attempt reached the server, so these changed details were not recorded. Check the recorded {kind}s before entering another one.</p>
        ) : (
          <p>
            {reason} Retrying sends the same {kind} again and can never record it twice. Changes you make now are sent with the same safety key until you
            start over.
          </p>
        )}
        <div className="flex flex-wrap gap-2">
          {!alreadyRecorded && (
            <Button size="sm" onClick={onRetry} loading={retrying}>
              {!retrying && <RefreshCw />} Retry safely
            </Button>
          )}
          <Button size="sm" variant="outline" asChild>
            <Link to={checkHref} target="_blank" rel="noopener">
              <ExternalLink /> Check recorded {kind}s
            </Link>
          </Button>
          <Button size="sm" variant="ghost" onClick={onStartOver} disabled={retrying}>
            {alreadyRecorded ? `Start a new ${kind}` : `It was not recorded, start over`}
          </Button>
        </div>
      </div>
    </InlineAlert>
  );
}
