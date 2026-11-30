#![allow(clippy::unnecessary_cast)]
use std::cell::{Cell, RefCell};

use objc2::rc::Retained;
use objc2::runtime::{AnyObject, NSObjectProtocol, ProtocolObject};
use objc2::{declare_class, msg_send, msg_send_id, mutability, sel, ClassType, DeclaredClass};
use objc2_foundation::{
    CGFloat, CGPoint, CGRect, CGSize, MainThreadMarker, NSArray, NSNotification,
    NSNotificationCenter, NSObject, NSSet, NSString, NSValue,
};
use objc2_ui_kit::{
    NSValueUIGeometryExtensions, UIBarButtonItem, UIBarButtonSystemItem, UICoordinateSpace,
    UIEvent, UIForceTouchCapability, UIGestureRecognizer, UIGestureRecognizerDelegate,
    UIGestureRecognizerState, UIKeyInput, UIKeyboardFrameEndUserInfoKey, UIKeyboardType,
    UIKeyboardWillChangeFrameNotification, UIKeyboardWillHideNotification, UIPanGestureRecognizer,
    UIPinchGestureRecognizer, UIResponder, UIReturnKeyType, UIRotationGestureRecognizer,
    UITapGestureRecognizer, UITextAutocapitalizationType, UITextAutocorrectionType,
    UITextInputTraits, UITextSpellCheckingType, UIToolbar, UITouch, UITouchPhase, UITouchType,
    UITraitEnvironment, UIView,
};

use super::app_state::{self, EventWrapper};
use super::window::WinitUIWindow;
use crate::dpi::PhysicalPosition;
use crate::event::{ElementState, Event, Force, KeyEvent, Touch, TouchPhase, WindowEvent};
use crate::keyboard::{Key, KeyCode, KeyLocation, NamedKey, NativeKeyCode, PhysicalKey};
use crate::platform::ios::ScreenKeyboard;
use crate::platform_impl::platform::DEVICE_ID;
use crate::platform_impl::KeyEventExtra;
use crate::window::{WindowAttributes, WindowId as RootWindowId};

pub struct WinitViewState {
    pinch_gesture_recognizer: RefCell<Option<Retained<UIPinchGestureRecognizer>>>,
    doubletap_gesture_recognizer: RefCell<Option<Retained<UITapGestureRecognizer>>>,
    rotation_gesture_recognizer: RefCell<Option<Retained<UIRotationGestureRecognizer>>>,
    pan_gesture_recognizer: RefCell<Option<Retained<UIPanGestureRecognizer>>>,

    // for iOS delta references the start of the Gesture
    rotation_last_delta: Cell<CGFloat>,
    pinch_last_delta: Cell<CGFloat>,
    pan_last_delta: Cell<CGPoint>,

    // The on-screen keyboard shown while the view takes text, the bar with Done above a pad that
    // has no return key, made the first time one is shown, and how far up the keyboard reaches.
    // AbyssEngine's (rust/patches/README.md).
    screen_keyboard: Cell<ScreenKeyboard>,
    done_bar: RefCell<Option<Retained<UIToolbar>>>,
    no_bar: RefCell<Option<Retained<UIView>>>,
    screen_keyboard_height: Cell<CGFloat>,
}

declare_class!(
    pub(crate) struct WinitView;

    unsafe impl ClassType for WinitView {
        #[inherits(UIResponder, NSObject)]
        type Super = UIView;
        type Mutability = mutability::MainThreadOnly;
        const NAME: &'static str = "WinitUIView";
    }

    impl DeclaredClass for WinitView {
        type Ivars = WinitViewState;
    }

    unsafe impl WinitView {
        #[method(drawRect:)]
        fn draw_rect(&self, rect: CGRect) {
            let mtm = MainThreadMarker::new().unwrap();
            let window = self.window().unwrap();
            app_state::handle_nonuser_event(
                mtm,
                EventWrapper::StaticEvent(Event::WindowEvent {
                    window_id: RootWindowId(window.id()),
                    event: WindowEvent::RedrawRequested,
                }),
            );
            let _: () = unsafe { msg_send![super(self), drawRect: rect] };
        }

        #[method(layoutSubviews)]
        fn layout_subviews(&self) {
            let mtm = MainThreadMarker::new().unwrap();
            let _: () = unsafe { msg_send![super(self), layoutSubviews] };

            let window = self.window().unwrap();
            let window_bounds = window.bounds();
            let screen = window.screen();
            let screen_space = screen.coordinateSpace();
            let screen_frame = self.convertRect_toCoordinateSpace(window_bounds, &screen_space);
            let scale_factor = screen.scale();
            let size = crate::dpi::LogicalSize {
                width: screen_frame.size.width as f64,
                height: screen_frame.size.height as f64,
            }
            .to_physical(scale_factor as f64);

            // If the app is started in landscape, the view frame and window bounds can be mismatched.
            // The view frame will be in portrait and the window bounds in landscape. So apply the
            // window bounds to the view frame to make it consistent.
            let view_frame = self.frame();
            if view_frame != window_bounds {
                self.setFrame(window_bounds);
            }

            app_state::handle_nonuser_event(
                mtm,
                EventWrapper::StaticEvent(Event::WindowEvent {
                    window_id: RootWindowId(window.id()),
                    event: WindowEvent::Resized(size),
                }),
            );
        }

        #[method(setContentScaleFactor:)]
        fn set_content_scale_factor(&self, untrusted_scale_factor: CGFloat) {
            let mtm = MainThreadMarker::new().unwrap();
            let _: () =
                unsafe { msg_send![super(self), setContentScaleFactor: untrusted_scale_factor] };

            // `window` is null when `setContentScaleFactor` is invoked prior to `[UIWindow
            // makeKeyAndVisible]` at window creation time (either manually or internally by
            // UIKit when the `UIView` is first created), in which case we send no events here
            let window = match self.window() {
                Some(window) => window,
                None => return,
            };
            // `setContentScaleFactor` may be called with a value of 0, which means "reset the
            // content scale factor to a device-specific default value", so we can't use the
            // parameter here. We can query the actual factor using the getter
            let scale_factor = self.contentScaleFactor();
            assert!(
                !scale_factor.is_nan()
                    && scale_factor.is_finite()
                    && scale_factor.is_sign_positive()
                    && scale_factor > 0.0,
                "invalid scale_factor set on UIView",
            );
            let scale_factor = scale_factor as f64;
            let bounds = self.bounds();
            let screen = window.screen();
            let screen_space = screen.coordinateSpace();
            let screen_frame = self.convertRect_toCoordinateSpace(bounds, &screen_space);
            let size = crate::dpi::LogicalSize {
                width: screen_frame.size.width as f64,
                height: screen_frame.size.height as f64,
            };
            let window_id = RootWindowId(window.id());
            app_state::handle_nonuser_events(
                mtm,
                std::iter::once(EventWrapper::ScaleFactorChanged(
                    app_state::ScaleFactorChanged {
                        window,
                        scale_factor,
                        suggested_size: size.to_physical(scale_factor),
                    },
                ))
                .chain(std::iter::once(EventWrapper::StaticEvent(
                    Event::WindowEvent {
                        window_id,
                        event: WindowEvent::Resized(size.to_physical(scale_factor)),
                    },
                ))),
            );
        }

        #[method(touchesBegan:withEvent:)]
        fn touches_began(&self, touches: &NSSet<UITouch>, _event: Option<&UIEvent>) {
            self.handle_touches(touches)
        }

        #[method(touchesMoved:withEvent:)]
        fn touches_moved(&self, touches: &NSSet<UITouch>, _event: Option<&UIEvent>) {
            self.handle_touches(touches)
        }

        #[method(touchesEnded:withEvent:)]
        fn touches_ended(&self, touches: &NSSet<UITouch>, _event: Option<&UIEvent>) {
            self.handle_touches(touches)
        }

        #[method(touchesCancelled:withEvent:)]
        fn touches_cancelled(&self, touches: &NSSet<UITouch>, _event: Option<&UIEvent>) {
            self.handle_touches(touches)
        }

        #[method(pinchGesture:)]
        fn pinch_gesture(&self, recognizer: &UIPinchGestureRecognizer) {
            let window = self.window().unwrap();

            let (phase, delta) = match recognizer.state() {
                UIGestureRecognizerState::Began => {
                    self.ivars().pinch_last_delta.set(recognizer.scale());
                    (TouchPhase::Started, 0.0)
                }
                UIGestureRecognizerState::Changed => {
                    let last_scale: f64 = self.ivars().pinch_last_delta.replace(recognizer.scale());
                    (TouchPhase::Moved, recognizer.scale() - last_scale)
                }
                UIGestureRecognizerState::Ended => {
                    let last_scale: f64 = self.ivars().pinch_last_delta.replace(0.0);
                    (TouchPhase::Moved, recognizer.scale() - last_scale)
                }
                UIGestureRecognizerState::Cancelled | UIGestureRecognizerState::Failed => {
                    self.ivars().rotation_last_delta.set(0.0);
                    // Pass -delta so that action is reversed
                    (TouchPhase::Cancelled, -recognizer.scale())
                }
                state => panic!("unexpected recognizer state: {state:?}"),
            };

            let gesture_event = EventWrapper::StaticEvent(Event::WindowEvent {
                window_id: RootWindowId(window.id()),
                event: WindowEvent::PinchGesture {
                    device_id: DEVICE_ID,
                    delta: delta as f64,
                    phase,
                },
            });

            let mtm = MainThreadMarker::new().unwrap();
            app_state::handle_nonuser_event(mtm, gesture_event);
        }

        #[method(doubleTapGesture:)]
        fn double_tap_gesture(&self, recognizer: &UITapGestureRecognizer) {
            let window = self.window().unwrap();

            if recognizer.state() == UIGestureRecognizerState::Ended {
                let gesture_event = EventWrapper::StaticEvent(Event::WindowEvent {
                    window_id: RootWindowId(window.id()),
                    event: WindowEvent::DoubleTapGesture {
                        device_id: DEVICE_ID,
                    },
                });

                let mtm = MainThreadMarker::new().unwrap();
                app_state::handle_nonuser_event(mtm, gesture_event);
            }
        }

        #[method(rotationGesture:)]
        fn rotation_gesture(&self, recognizer: &UIRotationGestureRecognizer) {
            let window = self.window().unwrap();

            let (phase, delta) = match recognizer.state() {
                UIGestureRecognizerState::Began => {
                    self.ivars().rotation_last_delta.set(0.0);

                    (TouchPhase::Started, 0.0)
                }
                UIGestureRecognizerState::Changed => {
                    let last_rotation = self.ivars().rotation_last_delta.replace(recognizer.rotation());

                    (TouchPhase::Moved, recognizer.rotation() - last_rotation)
                }
                UIGestureRecognizerState::Ended => {
                    let last_rotation = self.ivars().rotation_last_delta.replace(0.0);

                    (TouchPhase::Ended, recognizer.rotation() - last_rotation)
                }
                UIGestureRecognizerState::Cancelled | UIGestureRecognizerState::Failed => {
                    self.ivars().rotation_last_delta.set(0.0);

                    // Pass -delta so that action is reversed
                    (TouchPhase::Cancelled, -recognizer.rotation())
                }
                state => panic!("unexpected recognizer state: {state:?}"),
            };

            // Make delta negative to match macos, convert to degrees
            let gesture_event = EventWrapper::StaticEvent(Event::WindowEvent {
                window_id: RootWindowId(window.id()),
                event: WindowEvent::RotationGesture {
                    device_id: DEVICE_ID,
                    delta: -delta.to_degrees() as _,
                    phase,
                },
            });

            let mtm = MainThreadMarker::new().unwrap();
            app_state::handle_nonuser_event(mtm, gesture_event);
        }

        #[method(panGesture:)]
        fn pan_gesture(&self, recognizer: &UIPanGestureRecognizer) {
            let window = self.window().unwrap();

            let translation = recognizer.translationInView(Some(self));

            let (phase, dx, dy) = match recognizer.state() {
                UIGestureRecognizerState::Began => {
                    self.ivars().pan_last_delta.set(translation);

                    (TouchPhase::Started, 0.0, 0.0)
                }
                UIGestureRecognizerState::Changed => {
                    let last_pan: CGPoint = self.ivars().pan_last_delta.replace(translation);

                    let dx = translation.x - last_pan.x;
                    let dy = translation.y - last_pan.y;

                    (TouchPhase::Moved, dx, dy)
                }
                UIGestureRecognizerState::Ended => {
                    let last_pan: CGPoint = self.ivars().pan_last_delta.replace(CGPoint{x:0.0, y:0.0});

                    let dx = translation.x - last_pan.x;
                    let dy = translation.y - last_pan.y;

                    (TouchPhase::Ended, dx, dy)
                }
                UIGestureRecognizerState::Cancelled | UIGestureRecognizerState::Failed => {
                    let last_pan: CGPoint = self.ivars().pan_last_delta.replace(CGPoint{x:0.0, y:0.0});

                    // Pass -delta so that action is reversed
                    (TouchPhase::Cancelled, -last_pan.x, -last_pan.y)
                }
                state => panic!("unexpected recognizer state: {state:?}"),
            };


            let gesture_event = EventWrapper::StaticEvent(Event::WindowEvent {
                window_id: RootWindowId(window.id()),
                event: WindowEvent::PanGesture {
                    device_id: DEVICE_ID,
                    delta: PhysicalPosition::new(dx as _, dy as _),
                    phase,
                },
            });

            let mtm = MainThreadMarker::new().unwrap();
            app_state::handle_nonuser_event(mtm, gesture_event);
        }

        #[method(canBecomeFirstResponder)]
        fn can_become_first_responder(&self) -> bool {
            true
        }

        // What UIKit shows above the keyboard while the view is the first responder: the bar with
        // Done for a pad that has no return key, and a view of no height for another, never none;
        // see `set_screen_keyboard`.
        #[method_id(inputAccessoryView)]
        fn input_accessory_view(&self) -> Option<Retained<UIView>> {
            Some(self.accessory())
        }

        #[method(abyssScreenKeyboardDone:)]
        fn screen_keyboard_done(&self, _sender: Option<&AnyObject>) {
            self.handle_return();
        }

        // The keyboard's frame as it will end, in the screen's coordinates (UIWindow.h,
        // UIKeyboardFrameEndUserInfoKey), into the view's, where it covers the view's bottom.
        #[method(abyssKeyboardWillChangeFrame:)]
        fn keyboard_will_change_frame(&self, notification: &NSNotification) {
            let height = self.screen_keyboard_height_in(notification).unwrap_or(0.0);
            self.ivars().screen_keyboard_height.set(height);
        }

        #[method(abyssKeyboardWillHide:)]
        fn keyboard_will_hide(&self, _notification: &NSNotification) {
            self.ivars().screen_keyboard_height.set(0.0);
        }
    }

    unsafe impl NSObjectProtocol for WinitView {}

    unsafe impl UIGestureRecognizerDelegate for WinitView {
        #[method(gestureRecognizer:shouldRecognizeSimultaneouslyWithGestureRecognizer:)]
        fn should_recognize_simultaneously(&self, _gesture_recognizer: &UIGestureRecognizer, _other_gesture_recognizer: &UIGestureRecognizer) -> bool {
            true
        }
    }

    unsafe impl UITextInputTraits for WinitView {
        #[method(keyboardType)]
        fn keyboard_type(&self) -> UIKeyboardType {
            match self.ivars().screen_keyboard.get() {
                ScreenKeyboard::Text => UIKeyboardType::Default,
                ScreenKeyboard::Number => UIKeyboardType::NumberPad,
                ScreenKeyboard::Decimal => UIKeyboardType::DecimalPad,
                ScreenKeyboard::NumbersAndPunctuation => UIKeyboardType::NumbersAndPunctuation,
                ScreenKeyboard::Phone => UIKeyboardType::PhonePad,
                ScreenKeyboard::Email => UIKeyboardType::EmailAddress,
                ScreenKeyboard::Url => UIKeyboardType::URL,
                ScreenKeyboard::Password => UIKeyboardType::Default,
                ScreenKeyboard::Pin => UIKeyboardType::NumberPad,
            }
        }

        // A password's keyboard keeps no suggestions and learns nothing typed, and the system keeps
        // what is typed from what it records of the screen.
        #[method(isSecureTextEntry)]
        fn is_secure_text_entry(&self) -> bool {
            matches!(
                self.ivars().screen_keyboard.get(),
                ScreenKeyboard::Password | ScreenKeyboard::Pin
            )
        }

        #[method(returnKeyType)]
        fn return_key_type(&self) -> UIReturnKeyType {
            UIReturnKeyType::UIReturnKeyDone
        }

        #[method(autocapitalizationType)]
        fn autocapitalization_type(&self) -> UITextAutocapitalizationType {
            if self.is_plain() {
                UITextAutocapitalizationType::None
            } else {
                UITextAutocapitalizationType::Sentences
            }
        }

        #[method(autocorrectionType)]
        fn autocorrection_type(&self) -> UITextAutocorrectionType {
            if self.is_plain() {
                UITextAutocorrectionType::No
            } else {
                UITextAutocorrectionType::Default
            }
        }

        #[method(spellCheckingType)]
        fn spell_checking_type(&self) -> UITextSpellCheckingType {
            if self.is_plain() {
                UITextSpellCheckingType::No
            } else {
                UITextSpellCheckingType::Default
            }
        }
    }

    unsafe impl UIKeyInput for WinitView {
        #[method(hasText)]
        fn has_text(&self) -> bool {
            true
        }

        #[method(insertText:)]
        fn insert_text(&self, text: &NSString) {
            self.handle_insert_text(text)
        }

        #[method(deleteBackward)]
        fn delete_backward(&self) {
            self.handle_delete_backward()
        }
    }
);

/// Whether a keyboard is a pad with no return key, which has the bar with Done above it.
fn has_done_bar(keyboard: ScreenKeyboard) -> bool {
    matches!(
        keyboard,
        ScreenKeyboard::Number
            | ScreenKeyboard::Decimal
            | ScreenKeyboard::Phone
            | ScreenKeyboard::Pin
    )
}

impl WinitView {
    pub(crate) fn new(
        mtm: MainThreadMarker,
        window_attributes: &WindowAttributes,
        frame: CGRect,
    ) -> Retained<Self> {
        let this = mtm.alloc().set_ivars(WinitViewState {
            pinch_gesture_recognizer: RefCell::new(None),
            doubletap_gesture_recognizer: RefCell::new(None),
            rotation_gesture_recognizer: RefCell::new(None),
            pan_gesture_recognizer: RefCell::new(None),

            rotation_last_delta: Cell::new(0.0),
            pinch_last_delta: Cell::new(0.0),
            pan_last_delta: Cell::new(CGPoint { x: 0.0, y: 0.0 }),

            screen_keyboard: Cell::new(ScreenKeyboard::Text),
            done_bar: RefCell::new(None),
            no_bar: RefCell::new(None),
            screen_keyboard_height: Cell::new(0.0),
        });
        let this: Retained<Self> = unsafe { msg_send_id![super(this), initWithFrame: frame] };

        this.setMultipleTouchEnabled(true);

        // Removed by UIKit as the view goes, as an observer added with a selector is since iOS 9.
        unsafe {
            let center = NSNotificationCenter::defaultCenter();
            center.addObserver_selector_name_object(
                &this,
                sel!(abyssKeyboardWillChangeFrame:),
                Some(UIKeyboardWillChangeFrameNotification),
                None,
            );
            center.addObserver_selector_name_object(
                &this,
                sel!(abyssKeyboardWillHide:),
                Some(UIKeyboardWillHideNotification),
                None,
            );
        }

        if let Some(scale_factor) = window_attributes.platform_specific.scale_factor {
            this.setContentScaleFactor(scale_factor as _);
        }

        this
    }

    fn window(&self) -> Option<Retained<WinitUIWindow>> {
        // SAFETY: `WinitView`s are always installed in a `WinitUIWindow`
        (**self).window().map(|window| unsafe { Retained::cast(window) })
    }

    pub(crate) fn recognize_pinch_gesture(&self, should_recognize: bool) {
        let mtm = MainThreadMarker::from(self);
        if should_recognize {
            if self.ivars().pinch_gesture_recognizer.borrow().is_none() {
                let pinch = unsafe {
                    UIPinchGestureRecognizer::initWithTarget_action(
                        mtm.alloc(),
                        Some(self),
                        Some(sel!(pinchGesture:)),
                    )
                };
                pinch.setDelegate(Some(ProtocolObject::from_ref(self)));
                self.addGestureRecognizer(&pinch);
                self.ivars().pinch_gesture_recognizer.replace(Some(pinch));
            }
        } else if let Some(recognizer) = self.ivars().pinch_gesture_recognizer.take() {
            self.removeGestureRecognizer(&recognizer);
        }
    }

    pub(crate) fn recognize_pan_gesture(
        &self,
        should_recognize: bool,
        minimum_number_of_touches: u8,
        maximum_number_of_touches: u8,
    ) {
        let mtm = MainThreadMarker::from(self);
        if should_recognize {
            if self.ivars().pan_gesture_recognizer.borrow().is_none() {
                let pan = unsafe {
                    UIPanGestureRecognizer::initWithTarget_action(
                        mtm.alloc(),
                        Some(self),
                        Some(sel!(panGesture:)),
                    )
                };
                pan.setDelegate(Some(ProtocolObject::from_ref(self)));
                pan.setMinimumNumberOfTouches(minimum_number_of_touches as _);
                pan.setMaximumNumberOfTouches(maximum_number_of_touches as _);
                self.addGestureRecognizer(&pan);
                self.ivars().pan_gesture_recognizer.replace(Some(pan));
            }
        } else if let Some(recognizer) = self.ivars().pan_gesture_recognizer.take() {
            self.removeGestureRecognizer(&recognizer);
        }
    }

    pub(crate) fn recognize_doubletap_gesture(&self, should_recognize: bool) {
        let mtm = MainThreadMarker::from(self);
        if should_recognize {
            if self.ivars().doubletap_gesture_recognizer.borrow().is_none() {
                let tap = unsafe {
                    UITapGestureRecognizer::initWithTarget_action(
                        mtm.alloc(),
                        Some(self),
                        Some(sel!(doubleTapGesture:)),
                    )
                };
                tap.setDelegate(Some(ProtocolObject::from_ref(self)));
                tap.setNumberOfTapsRequired(2);
                tap.setNumberOfTouchesRequired(1);
                self.addGestureRecognizer(&tap);
                self.ivars().doubletap_gesture_recognizer.replace(Some(tap));
            }
        } else if let Some(recognizer) = self.ivars().doubletap_gesture_recognizer.take() {
            self.removeGestureRecognizer(&recognizer);
        }
    }

    pub(crate) fn recognize_rotation_gesture(&self, should_recognize: bool) {
        let mtm = MainThreadMarker::from(self);
        if should_recognize {
            if self.ivars().rotation_gesture_recognizer.borrow().is_none() {
                let rotation = unsafe {
                    UIRotationGestureRecognizer::initWithTarget_action(
                        mtm.alloc(),
                        Some(self),
                        Some(sel!(rotationGesture:)),
                    )
                };
                rotation.setDelegate(Some(ProtocolObject::from_ref(self)));
                self.addGestureRecognizer(&rotation);
                self.ivars().rotation_gesture_recognizer.replace(Some(rotation));
            }
        } else if let Some(recognizer) = self.ivars().rotation_gesture_recognizer.take() {
            self.removeGestureRecognizer(&recognizer);
        }
    }

    fn handle_touches(&self, touches: &NSSet<UITouch>) {
        let window = self.window().unwrap();
        let mut touch_events = Vec::new();
        let os_supports_force = app_state::os_capabilities().force_touch;
        for touch in touches {
            let logical_location = touch.locationInView(None);
            let touch_type = touch.r#type();
            let force = if os_supports_force {
                let trait_collection = self.traitCollection();
                let touch_capability = trait_collection.forceTouchCapability();
                // Both the OS _and_ the device need to be checked for force touch support.
                if touch_capability == UIForceTouchCapability::Available
                    || touch_type == UITouchType::Pencil
                {
                    let force = touch.force();
                    let max_possible_force = touch.maximumPossibleForce();
                    let altitude_angle: Option<f64> = if touch_type == UITouchType::Pencil {
                        let angle = touch.altitudeAngle();
                        Some(angle as _)
                    } else {
                        None
                    };
                    Some(Force::Calibrated {
                        force: force as _,
                        max_possible_force: max_possible_force as _,
                        altitude_angle,
                    })
                } else {
                    None
                }
            } else {
                None
            };
            let touch_id = touch as *const UITouch as u64;
            let phase = touch.phase();
            let phase = match phase {
                UITouchPhase::Began => TouchPhase::Started,
                UITouchPhase::Moved => TouchPhase::Moved,
                // 2 is UITouchPhase::Stationary and is not expected here
                UITouchPhase::Ended => TouchPhase::Ended,
                UITouchPhase::Cancelled => TouchPhase::Cancelled,
                _ => panic!("unexpected touch phase: {phase:?}"),
            };

            let physical_location = {
                let scale_factor = self.contentScaleFactor();
                PhysicalPosition::from_logical::<(f64, f64), f64>(
                    (logical_location.x as _, logical_location.y as _),
                    scale_factor as f64,
                )
            };
            touch_events.push(EventWrapper::StaticEvent(Event::WindowEvent {
                window_id: RootWindowId(window.id()),
                event: WindowEvent::Touch(Touch {
                    device_id: DEVICE_ID,
                    id: touch_id,
                    location: physical_location,
                    force,
                    phase,
                }),
            }));
        }
        let mtm = MainThreadMarker::new().unwrap();
        app_state::handle_nonuser_events(mtm, touch_events);
    }

    fn handle_insert_text(&self, text: &NSString) {
        let window = self.window().unwrap();
        let window_id = RootWindowId(window.id());
        let mtm = MainThreadMarker::new().unwrap();
        let text = text.to_string();
        // The keyboard's return key comes as a line break typed: the Enter key it stands for, as
        // the bar's Done is. AbyssEngine's.
        if text == "\n" {
            self.handle_return();
            return;
        }
        // send individual events for each character
        app_state::handle_nonuser_events(
            mtm,
            text.chars().flat_map(|c| {
                let text = smol_str::SmolStr::from_iter([c]);
                // Emit both press and release events
                [ElementState::Pressed, ElementState::Released].map(|state| {
                    EventWrapper::StaticEvent(Event::WindowEvent {
                        window_id,
                        event: WindowEvent::KeyboardInput {
                            event: KeyEvent {
                                text: if state == ElementState::Pressed {
                                    Some(text.clone())
                                } else {
                                    None
                                },
                                state,
                                location: KeyLocation::Standard,
                                repeat: false,
                                logical_key: Key::Character(text.clone()),
                                physical_key: PhysicalKey::Unidentified(
                                    NativeKeyCode::Unidentified,
                                ),
                                platform_specific: KeyEventExtra {},
                            },
                            is_synthetic: false,
                            device_id: DEVICE_ID,
                        },
                    })
                })
            }),
        );
    }

    /// The on-screen keyboard's return key, or its bar's Done, pressed and let go: Enter, with no
    /// key of a keyboard's under it, which tells it from a hardware keyboard's.
    fn handle_return(&self) {
        let Some(window) = self.window() else {
            return;
        };
        let window_id = RootWindowId(window.id());
        let mtm = MainThreadMarker::from(self);
        app_state::handle_nonuser_events(
            mtm,
            [ElementState::Pressed, ElementState::Released].map(|state| {
                EventWrapper::StaticEvent(Event::WindowEvent {
                    window_id,
                    event: WindowEvent::KeyboardInput {
                        device_id: DEVICE_ID,
                        event: KeyEvent {
                            state,
                            logical_key: Key::Named(NamedKey::Enter),
                            physical_key: PhysicalKey::Unidentified(NativeKeyCode::Unidentified),
                            platform_specific: KeyEventExtra {},
                            repeat: false,
                            location: KeyLocation::Standard,
                            text: None,
                        },
                        is_synthetic: false,
                    },
                })
            }),
        );
    }

    /// Sets the keyboard shown while the view takes text, and the one shown already to it.
    pub(crate) fn set_screen_keyboard(&self, keyboard: ScreenKeyboard) {
        let was = self.ivars().screen_keyboard.replace(keyboard);
        if was == keyboard || !unsafe { self.isFirstResponder() } {
            return;
        }
        if has_done_bar(was) != has_done_bar(keyboard) {
            // Closed and shown again where the bar comes or goes, with a view of no height in the
            // bar's place rather than none: a shown keyboard that loses its bar otherwise leaves
            // UIKit's host of the bar over the window once it closes, taking every touch, and
            // either one alone did not keep it from it (iOS 26.1, the iPhone 16e simulator).
            unsafe {
                self.resignFirstResponder();
                self.becomeFirstResponder();
            }
        } else {
            // UIKit reads the traits and the accessory again only as asked to.
            unsafe { self.reloadInputViews() };
        }
    }

    /// How far up from the view's bottom the on-screen keyboard reaches, in points.
    pub(crate) fn screen_keyboard_height(&self) -> f64 {
        self.ivars().screen_keyboard_height.get() as f64
    }

    /// Whether the keyboard makes no capitals and corrects nothing: an address's, and a password's.
    fn is_plain(&self) -> bool {
        matches!(
            self.ivars().screen_keyboard.get(),
            ScreenKeyboard::Email
                | ScreenKeyboard::Url
                | ScreenKeyboard::Password
                | ScreenKeyboard::Pin
        )
    }

    /// What is shown above the keyboard: the bar with Done above a pad that has no return key, and a
    /// view of no height above another; each made once.
    fn accessory(&self) -> Retained<UIView> {
        if !has_done_bar(self.ivars().screen_keyboard.get()) {
            let mut none = self.ivars().no_bar.borrow_mut();
            let none = none.get_or_insert_with(|| {
                let mtm = MainThreadMarker::from(self);
                UIView::initWithFrame(
                    mtm.alloc(),
                    CGRect::new(CGPoint::ZERO, CGSize::new(0.0, 0.0)),
                )
            });
            return Retained::clone(none);
        }
        let mut bar = self.ivars().done_bar.borrow_mut();
        let bar = bar.get_or_insert_with(|| {
            let mtm = MainThreadMarker::from(self);
            // As wide as the view, and as tall as sizeToFit makes a bar: UIKit stretches an
            // accessory across the keyboard and keeps its height.
            let frame = CGRect::new(CGPoint::ZERO, CGSize::new(self.bounds().size.width, 44.0));
            let toolbar = unsafe { UIToolbar::initWithFrame(mtm.alloc(), frame) };
            let space = unsafe { UIBarButtonItem::flexibleSpaceItem(mtm) };
            // The system's Done, which UIKit names in the player's language.
            let done = unsafe {
                UIBarButtonItem::initWithBarButtonSystemItem_target_action(
                    mtm.alloc(),
                    UIBarButtonSystemItem::Done,
                    Some(self),
                    Some(sel!(abyssScreenKeyboardDone:)),
                )
            };
            unsafe {
                toolbar.setItems(Some(&NSArray::from_vec(vec![space, done])));
                toolbar.sizeToFit();
            }
            toolbar
        });
        Retained::into_super(Retained::clone(bar))
    }

    /// How far up from the view's bottom the keyboard a notification tells of reaches: none for
    /// one that floats, or is split, clear of the bottom.
    fn screen_keyboard_height_in(&self, notification: &NSNotification) -> Option<CGFloat> {
        let info = unsafe { notification.userInfo() }?;
        let key: &AnyObject = unsafe { UIKeyboardFrameEndUserInfoKey }.as_ref();
        let value = unsafe { info.objectForKey(key) }?;
        let is_value: bool = unsafe { msg_send![&*value, isKindOfClass: NSValue::class()] };
        if !is_value {
            return None;
        }
        // SAFETY: an NSValue, as just asked.
        let value = unsafe { Retained::cast::<NSValue>(value) };
        let end = unsafe { value.CGRectValue() };
        let screen = self.window()?.screen().coordinateSpace();
        let frame = self.convertRect_fromCoordinateSpace(end, &screen);
        let bounds = self.bounds();
        let bottom = bounds.origin.y + bounds.size.height;
        // Half a point either way of the bottom, for a frame converted through the screen's scale.
        if frame.origin.y + frame.size.height < bottom - 0.5 {
            return Some(0.0);
        }
        Some((bottom - frame.origin.y).clamp(0.0, bounds.size.height))
    }

    fn handle_delete_backward(&self) {
        let window = self.window().unwrap();
        let window_id = RootWindowId(window.id());
        let mtm = MainThreadMarker::new().unwrap();
        app_state::handle_nonuser_events(
            mtm,
            [ElementState::Pressed, ElementState::Released].map(|state| {
                EventWrapper::StaticEvent(Event::WindowEvent {
                    window_id,
                    event: WindowEvent::KeyboardInput {
                        device_id: DEVICE_ID,
                        event: KeyEvent {
                            state,
                            logical_key: Key::Named(NamedKey::Backspace),
                            physical_key: PhysicalKey::Code(KeyCode::Backspace),
                            platform_specific: KeyEventExtra {},
                            repeat: false,
                            location: KeyLocation::Standard,
                            text: None,
                        },
                        is_synthetic: false,
                    },
                })
            }),
        );
    }
}
