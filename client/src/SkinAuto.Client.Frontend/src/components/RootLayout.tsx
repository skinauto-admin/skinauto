import { Outlet } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import { useGetProfiles } from '../api/generated/profiles/profiles';
import { useGetUpdate } from '../api/generated/update/update';
import { setViewedProfile } from '../profileScope';
import { useUpdateApply } from '../updateApply';
import { ActivityLog } from './ActivityLog';
import { OnboardingWizard } from './OnboardingWizard';
import { ServiceError } from './ServiceError';
import { Sidebar } from './Sidebar';
import { UpdateBanner } from './UpdateBanner';
import { Spinner } from './ui/Spinner';
import { PUSH_FALLBACK_MS } from '../realtime';

export function RootLayout() {
  const { t } = useTranslation();
  const { applying } = useUpdateApply();
  const profiles = useGetProfiles();
  const update = useGetUpdate({ query: { refetchInterval: PUSH_FALLBACK_MS } });

  if (applying) {
    return (
      <div className="flex h-full flex-col items-center justify-center gap-3 bg-canvas text-muted">
        <Spinner className="h-7 w-7" />
        <p className="text-sm">{t('update.restarting')}</p>
      </div>
    );
  }

  if (profiles.isError) {
    return <ServiceError onRetry={() => void profiles.refetch()} pending={profiles.isFetching} />;
  }

  if (!profiles.data) {
    return (
      <div className="flex h-full flex-col items-center justify-center gap-3 bg-canvas text-muted">
        <Spinner className="h-7 w-7" />
        <p className="text-sm">{t('loading')}</p>
      </div>
    );
  }

  // Before anything profile-scoped renders, so its queries are keyed and its requests addressed to this profile. The key
  // below remounts the shell on a switch, which is what makes every screen re-read its queries under the new profile.
  const viewedProfileId = (profiles.data.find((p) => p.viewed) ?? profiles.data[0])?.id ?? null;
  setViewedProfile(viewedProfileId);

  const available = update.data?.version;

  return (
    <div key={viewedProfileId ?? 'none'} className="flex h-full overflow-hidden bg-canvas text-ink-soft">
      <Sidebar version={update.data?.current} />
      <main className="flex min-h-0 min-w-0 flex-1 flex-col">
        {available && <UpdateBanner version={available} />}
        <div className="flex min-h-0 flex-1 flex-col">
          <Outlet />
        </div>
        <ActivityLog />
      </main>
      <OnboardingWizard />
    </div>
  );
}
