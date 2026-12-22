// The admin viewport (outer tab). Empty shell: no admin surfaces exist yet.
export function AdminViewport() {
  return (
    <div className="viewport-content">
      <div className="viewport-header">
        <span className="viewport-header-title">Admin Panel</span>
      </div>
      <p className="project-section-empty">No admin panels yet.</p>
    </div>
  );
}
