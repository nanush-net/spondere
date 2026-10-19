import { CatalogPools } from './CatalogPools';

// Pools viewport (outer tab). Every pool across every pool-eligible type. One
// viewport per catalog entity, so the pane gets the full width - the pool list
// and the entry editor can share it instead of stacking inside a narrow column.
export function PoolsViewport() {
  return (
    <div className="viewport-content">
      <div className="catalog-pane catalog-pane--fill">
        <CatalogPools />
      </div>
    </div>
  );
}
