import { AbilityConstant, common, Configuration, EnvironmentCallback } from '@kit.AbilityKit';
import { accessibility } from '@kit.AccessibilityKit';
import { BusinessError } from '@kit.BasicServicesKit';
import bridge from 'libavalonia_ohos_bridge.so';

/** Reports app-level preferences once per window stage, regardless of the number of hosted surfaces. */
export class AccessibilityPreferencesObserver {
  private context: common.UIAbilityContext;
  private running: boolean = false;
  private subscriptions: (() => void)[] = [];
  private settingChanged = (_enabled: boolean): void => this.refresh();

  constructor(context: common.UIAbilityContext) {
    this.context = context;
  }

  start(): void {
    if (this.running || typeof bridge.setAccessibilityPreferences !== 'function') {
      return;
    }
    this.running = true;
    this.observe(() => accessibility.onAnimationReduceStateChange(this.settingChanged),
      () => accessibility.offAnimationReduceStateChange(this.settingChanged));
    this.observe(() => accessibility.on('screenReaderStateChange', this.settingChanged),
      () => accessibility.off('screenReaderStateChange', this.settingChanged));
    this.observe(() => accessibility.on('touchGuideStateChange', this.settingChanged),
      () => accessibility.off('touchGuideStateChange', this.settingChanged));
    this.observeConfiguration();
    this.refresh();
  }

  stop(): void {
    this.running = false;
    for (const unsubscribe of this.subscriptions) {
      try {
        unsubscribe();
      } catch (_) {
        // Services may already be shutting down with the window stage.
      }
    }
    this.subscriptions = [];
  }

  refresh(config?: Configuration): void {
    if (!this.running) {
      return;
    }
    const current = config ?? this.context.config;
    bridge.setAccessibilityPreferences(this.readScale(current.fontSizeScale), this.readScale(current.fontWeightScale),
      this.readFlag(() => accessibility.isAnimationReduceEnabledSync()),
      this.readFlag(() => accessibility.isScreenReaderOpenSync()),
      this.readFlag(() => accessibility.isOpenTouchGuideSync()), current.language?.trim() ?? '');
  }

  private observeConfiguration(): void {
    const application = this.context.getApplicationContext();
    const listener: EnvironmentCallback = {
      onConfigurationUpdated: (config: Configuration): void => this.refresh(config),
      onMemoryLevel: (_level: AbilityConstant.MemoryLevel): void => {}
    };
    let id: number;
    this.observe(() => { id = application.on('environment', listener); }, () => {
      application.off('environment', id, (_error: BusinessError): void => {});
    });
  }

  private observe(subscribe: () => void, unsubscribe: () => void): void {
    try {
      subscribe();
      this.subscriptions.push(unsubscribe);
    } catch (_) {
      // The device may omit this system capability. Other preference sources still work.
    }
  }

  private readFlag(query: () => boolean): number {
    try {
      return query() ? 1 : 0;
    } catch (_) {
      return -1;
    }
  }

  private readScale(scale: number | undefined): number {
    return scale !== undefined && Number.isFinite(scale) && scale > 0 ? scale : -1;
  }
}
