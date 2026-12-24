import { useTranslation } from 'react-i18next';
import { postOpenExternal } from '../../api/generated/buying/buying';
import type { OperatorProblemResponse } from '../../api/generated/model';
import { IconAlertTriangle } from '../icons';

const isExternal = (link: string) => link.startsWith('https://') || link.startsWith('http://');

export function OperatorProblems({ problems }: { problems: OperatorProblemResponse[] }) {
  const { t } = useTranslation();

  return (
    <ul className="space-y-2">
      {problems.map((problem) => (
        <li
          key={problem.messageKey}
          className="flex items-start gap-2.5 rounded-md border border-warning-soft bg-warning-soft/40 px-3 py-2.5 text-sm text-ink"
        >
          <IconAlertTriangle className="mt-0.5 h-4 w-4 shrink-0 text-warning" />
          <span className="min-w-0">
            {t(problem.messageKey, { defaultValue: problem.message, detail: problem.detail })}
            {/* Some fixes are not in this app at all - a venue's own site owns the setting - so an absolute link goes to
                the system browser rather than becoming a route that does not exist. */}
            {problem.deepLink && isExternal(problem.deepLink) && (
              <button
                type="button"
                onClick={() => void postOpenExternal({ url: problem.deepLink! }).catch(() => {})}
                className="ml-1.5 font-medium text-primary hover:underline"
              >
                {t('operators.fix')}
              </button>
            )}
            {/* A hash href, not a typed Link: the venue picks the destination at runtime. */}
            {problem.deepLink && !isExternal(problem.deepLink) && problem.deepLink !== '/operators' && (
              <a href={`#${problem.deepLink}`} className="ml-1.5 font-medium text-primary hover:underline">
                {t('operators.fix')}
              </a>
            )}
          </span>
        </li>
      ))}
    </ul>
  );
}
