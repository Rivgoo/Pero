import type { ChangeEvent, KeyboardEvent } from 'react';
import { IconSearch, IconX } from '@tabler/icons-react';
import { Input, type InputProps } from './Input';
import styles from './SearchInput.module.css';

export interface SearchInputProps extends Omit<InputProps, 'leftSlot' | 'rightSlot' | 'type'> {
  readonly value: string;
  readonly onChangeValue?: (value: string) => void;
  readonly onClear?: () => void;
  readonly clearAriaLabel?: string;
}

export function SearchInput({
  value,
  onChangeValue,
  onChange,
  onClear,
  onKeyDown,
  clearAriaLabel = 'Очистити пошук',
  placeholder = 'Пошук…',
  ...props
}: SearchInputProps) {
  const handleChange = (event: ChangeEvent<HTMLInputElement>) => {
    onChange?.(event);
    onChangeValue?.(event.target.value);
  };

  const handleClear = () => {
    onClear?.();
    onChangeValue?.('');
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Escape' && value.length > 0) {
      event.preventDefault();
      handleClear();
    }
    onKeyDown?.(event);
  };

  return (
    <Input
      type="search"
      value={value}
      onChange={handleChange}
      onKeyDown={handleKeyDown}
      placeholder={placeholder}
      leftSlot={<IconSearch size={18} aria-hidden="true" />}
      rightSlot={
        value.length > 0 ? (
          <button
            type="button"
            className={styles.clearButton}
            onClick={handleClear}
            aria-label={clearAriaLabel}
          >
            <IconX size={15} aria-hidden="true" />
          </button>
        ) : null
      }
      {...props}
    />
  );
}
