import { useGetSteamStatus } from '../../api/generated/steam/steam';
import { AccountPanel } from './AccountPanel';
import { BackupGate } from './BackupGate';
import { ConnectSteam } from './ConnectSteam';
import { ConnectedPanel } from './ConnectedPanel';
import { LinkAuthenticator } from './LinkAuthenticator';
import { TradeLogPanel } from './TradeLogPanel';
import { LoadError } from '../ui/LoadError';
import { Spinner } from '../ui/Spinner';

export function SteamSection() {
  const status = useGetSteamStatus();

  const connected = status.data?.connected ?? false;
  const linked = status.data?.linked ?? false;
  const backedUp = status.data?.backupsAcknowledged ?? false;

  // Until the status is known, "not connected" would be a guess, and offering the connect wizard to an account that is
  // linked - or whose status merely failed to load - tells the user their Steam account is gone.
  if (status.isPending) {
    return (
      <div className="flex justify-center py-6">
        <Spinner className="h-5 w-5" />
      </div>
    );
  }

  if (status.isError && !status.data) {
    return <LoadError error={status.error} onRetry={() => status.refetch()} />;
  }

  if (!connected) {
    return <ConnectSteam />;
  }

  if (!linked) {
    return (
      <>
        <ConnectedPanel
          steamId={status.data?.steamId}
          profileName={status.data?.profileName}
          avatarUrl={status.data?.avatarUrl}
        />
        <LinkAuthenticator />
      </>
    );
  }

  if (!backedUp) {
    return (
      <>
        <ConnectedPanel
          steamId={status.data?.steamId}
          profileName={status.data?.profileName}
          avatarUrl={status.data?.avatarUrl}
        />
        <BackupGate />
      </>
    );
  }

  return (
    <>
      {status.data && <AccountPanel status={status.data} />}
      <TradeLogPanel />
    </>
  );
}
