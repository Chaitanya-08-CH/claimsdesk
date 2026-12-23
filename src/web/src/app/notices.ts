import { createContext, useContext } from 'react';

/** Shows and announces a message on a page. Without a path, on the current one. */
export type Announce = (message: string, path?: string) => void;

export const NoticeContext = createContext<Announce>(() => undefined);

export const useAnnounce = () => useContext(NoticeContext);
