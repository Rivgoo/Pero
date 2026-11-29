import { createPortal } from 'react-dom';
import { Toast } from './Toast';
import { useToastStore } from './toastStore';
import styles from './Toast.module.css';

export function ToastContainer() {
  const toasts = useToastStore((s) => s.toasts);
  if (typeof document === 'undefined' || toasts.length === 0) {
    return null;
  }

  return createPortal(
    <div className={styles.container}>
      {toasts.map((toast) => (
        <Toast key={toast.id} toast={toast} />
      ))}
    </div>,
    document.body
  );
}
