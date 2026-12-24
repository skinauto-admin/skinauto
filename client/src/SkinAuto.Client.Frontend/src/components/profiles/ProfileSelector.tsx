import { useQueryClient } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { ProfileResponse } from '../../api/generated/model';
import {
  getGetProfilesQueryKey,
  postProfilesIdView,
  useDeleteProfilesId,
  useGetProfiles,
  usePostProfiles,
  usePostProfilesIdView,
  usePutProfilesId
} from '../../api/generated/profiles/profiles';
import { IconCheck, IconChevronDown, IconPencil, IconPlus, IconTrash, IconUser } from '../icons';
import { cn } from '../ui/utils';
import { DeleteProfileDialog } from './DeleteProfileDialog';
import { ProfileNameDialog } from './ProfileNameDialog';

type Dialog = 'add' | 'rename' | 'delete' | null;

// A dot per profile, because they all trade at once: this is the only place the user can see that the profile they are not
// looking at is working. Switching only changes what the screens are scoped to - nothing starts or stops.
export function ProfileSelector() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const [dialog, setDialog] = useState<Dialog>(null);

  const profiles = useGetProfiles();
  const rows = profiles.data ?? [];
  const viewed = rows.find((p) => p.viewed) ?? rows[0];

  // The viewed flag drives the shell: flipping it in the cache remounts every screen under the new profile's own cache
  // (see profileScope) at once, rather than after the profile list refetches.
  const rescope = (viewedId?: string) => {
    if (viewedId) {
      queryClient.setQueryData<ProfileResponse[]>(getGetProfilesQueryKey(), (rows) =>
        rows?.map((p) => ({ ...p, viewed: p.id === viewedId }))
      );
    }
    return queryClient.invalidateQueries({ queryKey: getGetProfilesQueryKey() });
  };

  const view = usePostProfilesIdView({ mutation: { onSuccess: (profile) => rescope(profile.id) } });
  const add = usePostProfiles({
    mutation: {
      onSuccess: async (profile) => {
        setDialog(null);
        await postProfilesIdView(profile.id);
        await rescope(profile.id);
        // A new profile has no Steam account, and linking one is the first thing it needs.
        void navigate({ to: '/steam' });
      }
    }
  });
  // Closed before the cache work, not after: these dialogs are keyed by the profile they were opened for, so a refetch
  // that lands while one is still open remounts it against whatever profile is viewed now - which after a delete is the
  // one that is left, and reads as a second confirmation nobody asked for.
  const rename = usePutProfilesId({
    mutation: {
      onSuccess: async () => {
        setDialog(null);
        await queryClient.invalidateQueries({ queryKey: getGetProfilesQueryKey() });
      }
    }
  });
  const remove = useDeleteProfilesId({
    mutation: {
      onSuccess: async () => {
        setDialog(null);
        await rescope();
      }
    }
  });

  useEffect(() => {
    if (!open) {
      return;
    }
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setOpen(false);
      }
    };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [open]);

  const closeDialog = () => {
    setDialog(null);
    add.reset();
    rename.reset();
    remove.reset();
  };

  if (!viewed) {
    return null;
  }

  return (
    <div className="relative px-2 pb-1 lg:px-3">
      <button
        type="button"
        onClick={() => setOpen((o) => !o)}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-label={t('profiles.menu')}
        className={cn(
          'flex w-full items-center gap-2 rounded-control border px-2 py-2 text-left transition-colors',
          open ? 'border-border-strong bg-surface-muted' : 'border-border bg-surface hover:bg-surface-muted'
        )}
      >
        <RunningDot profile={viewed} />
        <span className="hidden min-w-0 flex-1 lg:block">
          <span className="block truncate text-sm font-medium text-ink">{viewed.name}</span>
          <span className="block text-xs text-muted">{t('profiles.label')}</span>
        </span>
        <IconChevronDown
          className={cn('hidden h-4 w-4 shrink-0 text-muted transition-transform lg:block', open && 'rotate-180')}
        />
      </button>

      {open && (
        <>
          <button
            type="button"
            aria-hidden="true"
            tabIndex={-1}
            className="fixed inset-0 z-10 cursor-default"
            onClick={() => setOpen(false)}
          />
          <div
            role="menu"
            className="absolute left-2 z-20 mt-1 w-56 overflow-hidden rounded-card border border-border bg-surface shadow-soft lg:left-3 lg:right-3 lg:w-auto [animation:menu-in_120ms_ease-out]"
          >
            <div className="max-h-64 overflow-y-auto p-1">
              {rows.map((profile) => (
                <button
                  key={profile.id}
                  type="button"
                  role="menuitemradio"
                  aria-checked={profile.viewed}
                  onClick={() => {
                    setOpen(false);
                    if (!profile.viewed) {
                      view.mutate({ id: profile.id });
                    }
                  }}
                  className="group flex w-full items-center gap-2.5 rounded-control px-2.5 py-2 text-sm text-ink-soft transition-colors hover:bg-surface-muted"
                >
                  <RunningDot profile={profile} />
                  <span className="min-w-0 flex-1 truncate text-left font-medium">{profile.name}</span>
                  {profile.viewed && <IconCheck className="h-4 w-4 shrink-0 text-primary" />}
                </button>
              ))}
            </div>
            <div className="border-t border-border p-1">
              <MenuAction
                icon={<IconPlus className="h-4 w-4" />}
                label={t('profiles.add')}
                onClick={() => {
                  setOpen(false);
                  setDialog('add');
                }}
              />
              <MenuAction
                icon={<IconPencil className="h-4 w-4" />}
                label={t('profiles.rename')}
                onClick={() => {
                  setOpen(false);
                  setDialog('rename');
                }}
              />
              <MenuAction
                icon={<IconTrash className="h-4 w-4" />}
                label={t('profiles.delete')}
                danger
                onClick={() => {
                  setOpen(false);
                  setDialog('delete');
                }}
              />
            </div>
          </div>
        </>
      )}

      <ProfileNameDialog
        open={dialog === 'add'}
        title={t('profiles.addTitle')}
        body={t('profiles.addBody')}
        confirmLabel={t('profiles.addConfirm')}
        pending={add.isPending}
        error={add.error?.message}
        onSubmit={(name) => add.mutate({ data: { name } })}
        onClose={closeDialog}
      />
      <ProfileNameDialog
        open={dialog === 'rename'}
        title={t('profiles.renameTitle')}
        confirmLabel={t('profiles.rename')}
        initialName={viewed.name}
        pending={rename.isPending}
        error={rename.error?.message}
        onSubmit={(name) => rename.mutate({ id: viewed!.id, data: { name } })}
        onClose={closeDialog}
      />
      <DeleteProfileDialog
        open={dialog === 'delete'}
        name={viewed.name}
        pending={remove.isPending}
        error={remove.error?.message}
        onConfirm={() => remove.mutate({ id: viewed!.id })}
        onClose={closeDialog}
      />
    </div>
  );
}

function RunningDot({ profile }: { profile: ProfileResponse }) {
  const { t } = useTranslation();
  const running = profile.buying || profile.selling;
  return (
    <span
      role="status"
      aria-label={running ? t('profiles.running') : t('profiles.idle')}
      title={running ? t('profiles.running') : t('profiles.idle')}
      className="grid h-7 w-7 shrink-0 place-items-center rounded-full bg-surface-muted ring-1 ring-inset ring-border"
    >
      {running ? (
        <span className="flex h-2 w-2">
          <span className="absolute inline-flex h-2 w-2 animate-ping rounded-full bg-primary opacity-75" />
          <span className="relative inline-flex h-2 w-2 rounded-full bg-primary" />
        </span>
      ) : (
        <IconUser className="h-3.5 w-3.5 text-muted" />
      )}
    </span>
  );
}

function MenuAction({
  icon,
  label,
  danger,
  onClick
}: {
  icon: React.ReactNode;
  label: string;
  danger?: boolean;
  onClick: () => void;
}) {
  return (
    <button
      type="button"
      role="menuitem"
      onClick={onClick}
      className={cn(
        'group flex w-full items-center gap-2.5 rounded-control px-2.5 py-2 text-sm font-medium text-ink-soft transition-colors',
        danger ? 'hover:bg-danger-soft hover:text-danger' : 'hover:bg-primary-soft hover:text-primary'
      )}
    >
      <span className="shrink-0 text-muted transition-colors group-hover:text-current">{icon}</span>
      {label}
    </button>
  );
}
