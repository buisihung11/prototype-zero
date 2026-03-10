import type React from 'react';
import { useState } from 'react';
import { SafeRemoteWrapper } from '@org/module-injection';
import type {
  RemoteModuleHostProps,
  RemediationInput,
  RemediationOutput,
} from '@org/remediation-contract';

const CATEGORIES = [
  { id: 'motor', label: 'Motor & Auto' },
  { id: 'property', label: 'Property & Real Estate' },
  { id: 'casualty', label: 'Casualty & Liability' },
  { id: 'marine', label: 'Marine & Transit' },
  { id: 'health', label: 'Health & Medical' },
];

function ClassificationForm({
  input,
  onComplete,
}: {
  input: RemediationInput<'classification', 1>;
  onComplete: (output: RemediationOutput<'classification', 1>) => void;
}) {
  const [selectedCategory, setSelectedCategory] = useState<string>('');
  const [confidence, setConfidence] = useState<number>(85);
  const [rationale, setRationale] = useState<string>('');
  const [processing, setProcessing] = useState(false);

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedCategory) return;

    setProcessing(true);
    onComplete({
      selectedCategory,
      confidence: Number(confidence),
      rationale: rationale || undefined,
    });
  };

  return (
    <form onSubmit={handleSubmit} className="space-y-6">
      <div>
        <h3 className="text-lg font-medium text-gray-900 mb-1">
          Classifier Assistance
        </h3>
        <p className="text-sm text-gray-500">
          Review claim{' '}
          <span className="font-mono bg-gray-100 px-1 rounded">
            {input.claimId}
          </span>{' '}
          and assign it to the correct business taxonomy.
        </p>
      </div>

      <div className="space-y-4">
        <div>
          <label
            htmlFor="category"
            className="block text-sm font-medium text-gray-700 mb-1"
          >
            Primary Taxonomy Line <span className="text-red-500">*</span>
          </label>
          <select
            id="category"
            value={selectedCategory}
            onChange={(e: React.ChangeEvent<HTMLSelectElement>) =>
              setSelectedCategory(e.target.value)
            }
            className="w-full rounded-md border border-gray-300 px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-blue-500"
            required
          >
            <option value="" disabled>
              Select a category...
            </option>
            {CATEGORIES.map((cat) => (
              <option key={cat.id} value={cat.id}>
                {cat.label}
              </option>
            ))}
          </select>
        </div>

        <div>
          <label
            htmlFor="confidence"
            className="block text-sm font-medium text-gray-700 mb-1"
          >
            Confidence Score (%)
          </label>
          <div className="flex items-center gap-3">
            <input
              type="range"
              id="confidence"
              min="0"
              max="100"
              value={confidence}
              onChange={(e: React.ChangeEvent<HTMLInputElement>) =>
                setConfidence(Number(e.target.value))
              }
              className="flex-1"
            />
            <span className="text-sm font-mono w-12 text-right">
              {confidence}%
            </span>
          </div>
        </div>

        <div>
          <label
            htmlFor="rationale"
            className="block text-sm font-medium text-gray-700 mb-1"
          >
            Re-classification Rationale (Optional)
          </label>
          <textarea
            id="rationale"
            value={rationale}
            onChange={(e: React.ChangeEvent<HTMLTextAreaElement>) =>
              setRationale(e.target.value)
            }
            placeholder="Briefly explain why this classification applies..."
            className="w-full rounded-md border border-gray-300 px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-blue-500 min-h-[80px]"
          />
        </div>
      </div>

      <div className="pt-4 border-t border-gray-200">
        <button
          type="submit"
          disabled={processing || !selectedCategory}
          className="w-full bg-blue-600 text-white rounded-md py-2 px-4 text-sm font-medium hover:bg-blue-700 focus:outline-none focus:ring-2 focus:ring-blue-500 focus:ring-offset-2 disabled:bg-blue-300 disabled:cursor-not-allowed transition-colors"
        >
          {processing ? 'Applying Classification...' : 'Classify Claim'}
        </button>
      </div>
    </form>
  );
}

export function App({ claimId, onComplete, onError }: RemoteModuleHostProps) {
  const rawEnvelope = {
    type: 'classification' as const,
    version: 1 as const,
    payload: { claimId },
  };

  return (
    <SafeRemoteWrapper
      remediationType="classification"
      version={1}
      rawInput={rawEnvelope}
      onSuccess={onComplete}
      onError={onError}
    >
      {({ input, onComplete: handleComplete }) => (
        <ClassificationForm
          input={input as RemediationInput<'classification', 1>}
          onComplete={handleComplete}
        />
      )}
    </SafeRemoteWrapper>
  );
}

export default App;
