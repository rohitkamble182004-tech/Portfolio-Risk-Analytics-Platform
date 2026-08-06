import React from "react";

/* ─── Method selector ───────────────────────────────────────────────────── */
export function MethodSelector({
  methods,
  selected,
  onChange,
}: {
  methods: { id: string; description: string }[];
  selected: string;
  onChange: (method: string) => void;
}) {
  return (
    <div className="method-selector">
      <span className="method-selector__label">Calculation Method</span>
      <div className="method-selector__options">
        {methods.map((m) => (
          <button
            key={m.id}
            className={`method-selector__option ${selected === m.id ? "active" : ""}`}
            onClick={() => onChange(m.id)}
          >
            {m.id.charAt(0).toUpperCase() + m.id.slice(1)}
            <span className="method-selector__desc">{m.description}</span>
          </button>
        ))}
      </div>
    </div>
  );
}