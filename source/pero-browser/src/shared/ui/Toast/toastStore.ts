import { create } from 'zustand';

export type ToastVariant = 'success' | 'error' | 'warning' | 'info';

export interface ToastAction {
  readonly label: string;
  readonly onClick: () => void;
}

export interface ToastData {
  readonly id: string;
  readonly variant: ToastVariant;
  readonly message: string;
  readonly description?: string;
  readonly action?: ToastAction;
  readonly duration?: number;
}

export interface ToastInput {
  readonly variant?: ToastVariant;
  readonly message: string;
  readonly description?: string;
  readonly action?: ToastAction;
  readonly duration?: number;
}

export interface ToastStore {
  readonly toasts: ReadonlyArray<ToastData>;
  addToast: (toast: ToastInput) => string;
  removeToast: (id: string) => void;
  clearAll: () => void;
}

const MAX_TOASTS = 3;

export const useToastStore = create<ToastStore>((set) => ({
  toasts: [],

  addToast: (toast) => {
    const id = crypto.randomUUID();
    const variant: ToastVariant = toast.variant ?? 'info';

    set((state) => {
      const duplicate = state.toasts.find(
        (t) => t.message === toast.message && t.variant === variant
      );
      if (duplicate) {
        return {
          toasts: state.toasts.map((t) =>
            t.id === duplicate.id ? { ...t, duration: toast.duration ?? 4500 } : t
          )
        };
      }

      const next: ToastData[] = [
        ...state.toasts,
        {
          id,
          variant,
          message: toast.message,
          description: toast.description,
          action: toast.action,
          duration: toast.duration
        }
      ];

      return {
        toasts: next.length > MAX_TOASTS ? next.slice(-MAX_TOASTS) : next
      };
    });

    return id;
  },

  removeToast: (id) =>
    set((state) => ({
      toasts: state.toasts.filter((t) => t.id !== id)
    })),

  clearAll: () => set({ toasts: [] })
}));
