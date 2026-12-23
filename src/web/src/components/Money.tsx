import { formatMoney } from '../lib/format.ts';
import ui from './ui.module.css';

export const Money = ({ amount }: { amount: string }) => (
  <span className={ui.money}>{formatMoney(amount)}</span>
);
