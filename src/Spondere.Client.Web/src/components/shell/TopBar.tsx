export function TopBar() {
  return (
    <div className="top-bar">
      <div className="top-bar-left">
        <div className="top-bar-brand">
          <img src="/LogoMark.png" alt="Spondere" className="top-bar-logo" />
          <span className="top-bar-brand-name">SPONDERE</span>
        </div>
        <div className="top-bar-menu">
          <button className="top-bar-menu-item">File</button>
          <button className="top-bar-menu-item">Window</button>
          <button className="top-bar-menu-item">Help</button>
        </div>
      </div>
    </div>
  );
}