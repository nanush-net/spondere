import { ThemeMenu } from './ThemeMenu';

export function TopBar() {
  return (
    <div className="top-bar">
      <div className="top-bar-left">
        <div className="top-bar-brand">
          <img src="/favicon.svg" alt="Spondere" className="top-bar-logo" />
          <span className="top-bar-brand-name">Spondere</span>
        </div>
      </div>
      <div className="top-bar-right">
        <ThemeMenu />
      </div>
    </div>
  );
}
