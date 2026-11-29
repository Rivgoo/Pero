import type { ReactNode } from 'react';
import { Slider, type SliderProps } from './Slider';
import styles from './Slider.module.css';

export interface SliderFieldProps extends Omit<SliderProps, 'ariaLabel'> {
  readonly label: string;
  readonly description?: ReactNode;
  readonly formatValue?: (val: number) => string;
}

export function SliderField({
  label,
  description,
  formatValue,
  value,
  ...sliderProps
}: SliderFieldProps) {
  return (
    <div className={styles.fieldContainer}>
      <div className={styles.fieldHeader}>
        <div>
          <div className={styles.fieldLabel}>{label}</div>
          {description && <div className={styles.fieldDescription}>{description}</div>}
        </div>
        <span className={styles.fieldValue}>
          {formatValue ? formatValue(value) : String(value)}
        </span>
      </div>
      <Slider ariaLabel={label} value={value} {...sliderProps} />
    </div>
  );
}
