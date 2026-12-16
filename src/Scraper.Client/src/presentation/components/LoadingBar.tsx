import { useIsFetching, useIsMutating } from '@tanstack/react-query';

/** A thin indeterminate bar at the top of the window while any request is running. */
export function LoadingBar() {
  const busy = useIsFetching() + useIsMutating() > 0;
  if (!busy) return null;
  return (
    <div className="loadbar" role="progressbar" aria-label="Loading">
      <div />
    </div>
  );
}
