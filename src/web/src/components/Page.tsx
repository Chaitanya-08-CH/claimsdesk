import { useEffect, useRef, type ReactNode } from 'react';
import { NavigationType, useNavigationType } from 'react-router';
import css from './Page.module.css';

interface Props {
  title: string;
  /** Shown beside the title, such as a status or a button. */
  aside?: ReactNode;
  children: ReactNode;
}

let isFirstPage = true;

/** Sets the tab title and moves focus to the heading after navigation, as a page load would. */
export function Page({ title, aside, children }: Props) {
  const heading = useRef<HTMLHeadingElement>(null);
  const navigation = useNavigationType();

  useEffect(() => {
    if (!isFirstPage && navigation !== NavigationType.Replace) heading.current?.focus();
    isFirstPage = false;
    // Only when the page opens; a title that changes later must not move focus.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  return (
    <>
      <title>{`${title} | ClaimsDesk`}</title>
      <div className={css.header}>
        <h1 ref={heading} tabIndex={-1}>
          {title}
        </h1>
        {aside}
      </div>
      <div className={css.body}>{children}</div>
    </>
  );
}
