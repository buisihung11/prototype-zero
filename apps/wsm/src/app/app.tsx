import { Route, Routes, Navigate } from 'react-router-dom';
import { Layout } from '../components/layout';
import { ClaimsListPage } from '../pages/claims-list';
import { ClaimDetailPage } from '../pages/claim-detail';
import { RemediationPage } from '../pages/remediation';

export function App() {
  return (
    <Routes>
      <Route element={<Layout />}>
        <Route path="/claims" element={<ClaimsListPage />} />
        <Route path="/claims/:claimId" element={<ClaimDetailPage />} />
        <Route path="/claims/:claimId/remediation" element={<RemediationPage />} />
        <Route path="/" element={<Navigate to="/claims" replace />} />
        <Route
          path="*"
          element={
            <div className="text-center py-12 text-gray-500">
              <h2 className="text-xl font-bold mb-2">404</h2>
              <p>Page not found</p>
            </div>
          }
        />
      </Route>
    </Routes>
  );
}

export default App;
