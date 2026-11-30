#![allow(clippy::unnecessary_cast)]
use std::cell::{Cell, RefCell};

use block2::{Block, RcBlock};
use objc2::rc::{Retained, Weak};
use objc2::runtime::{AnyObject, Bool, NSObjectProtocol, ProtocolObject};
use objc2::{declare_class, msg_send, msg_send_id, mutability, sel, ClassType, DeclaredClass};
use objc2_foundation::{
    CGFloat, CGPoint, CGRect, CGSize, MainThreadMarker, NSArray, NSNotification,
    NSNotificationCenter, NSObject, NSSet, NSString, NSUInteger, NSValue,
};
use objc2_ui_kit::{
    NSValueUIGeometryExtensions, UIBarButtonItem, UIBarButtonSystemItem, UIControl,
    UICoordinateSpace, UIEvent, UIForceTouchCapability, UIGestureRecognizer,
    UIGestureRecognizerDelegate, UIGestureRecognizerState, UIKeyInput,
    UIKeyboardAnimationCurveUserInfoKey, UIKeyboardAnimationDurationUserInfoKey,
    UIKeyboardFrameEndUserInfoKey, UIKeyboardType, UIKeyboardWillChangeFrameNotification,
    UIKeyboardWillHideNotification, UIPanGestureRecognizer, UIPinchGestureRecognizer, UIResponder,
    UIReturnKeyType, UIRotationGestureRecognizer, UITapGestureRecognizer,
    UITextAutocapitalizationType, UITextAutocorrectionType, UITextContentTypePassword, UITextField,
    UITextFieldDelegate, UITextFieldTextDidChangeNotification, UITextInput, UITextInputTraits,
    UITextSpellCheckingType, UIToolbar, UITouch, UITouchPhase, UITouchType, UITraitEnvironment,
    UIView,
};

use super::app_state::{self, EventWrapper};
use super::window::WinitUIWindow;
use crate::dpi::PhysicalPosition;
use crate::event::{ElementState, Event, Force, KeyEvent, Touch, TouchPhase, WindowEvent};
use crate::keyboard::{Key, KeyCode, KeyLocation, NamedKey, NativeKeyCode, PhysicalKey};
use crate::platform::ios::{ScreenKeyboard, ScreenKeyboardHeight};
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

    // The on-screen keyboard shown while the view takes text, the two hidden text fields that show
    // it (`KeyboardField`) and which of them is the one in use; where the keyboard's slide began
    // and where it goes, in points up from the view's bottom, and an unseen view UIKit moves
    // between the two along the keyboard's own curve. AbyssEngine's (rust/patches/README.md).
    screen_keyboard: Cell<ScreenKeyboard>,
    keyboard_fields: RefCell<Vec<Retained<KeyboardField>>>,
    keyboard_field: Cell<usize>,
    keyboard_from: Cell<CGFloat>,
    keyboard_to: Cell<CGFloat>,
    keyboard_probe: RefCell<Option<Retained<UIView>>>,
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

        // Never the first responder: a hidden text field takes the keys. Allowed, UIKit made this
        // view the first responder as soon as a text field in it resigned (iOS 26.1 in the
        // simulator), and, taking keys (`UIKeyInput`), it showed a keyboard no field asked for.
        #[method(canBecomeFirstResponder)]
        fn can_become_first_responder(&self) -> bool {
            false
        }

        // The keyboard's frame as it will end, in the screen's coordinates (UIWindow.h,
        // UIKeyboardFrameEndUserInfoKey), into the view's, where it covers the view's bottom.
        #[method(abyssKeyboardWillChangeFrame:)]
        fn keyboard_will_change_frame(&self, notification: &NSNotification) {
            let to = self.screen_keyboard_height_in(notification).unwrap_or(0.0);
            self.slide_screen_keyboard(to, notification);
        }

        #[method(abyssKeyboardWillHide:)]
        fn keyboard_will_hide(&self, notification: &NSNotification) {
            self.slide_screen_keyboard(0.0, notification);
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

/// How long the keyboard's slide a notification tells of takes, in seconds, and its curve's number.
fn animation_in(notification: &NSNotification) -> (f64, isize) {
    let Some(info) = (unsafe { notification.userInfo() }) else {
        return (0.0, 0);
    };
    let number = |key: &NSString| unsafe { info.objectForKey(key.as_ref()) };
    let duration = number(unsafe { UIKeyboardAnimationDurationUserInfoKey })
        .map_or(0.0, |value| unsafe { msg_send![&value, doubleValue] });
    let curve = number(unsafe { UIKeyboardAnimationCurveUserInfoKey })
        .map_or(0, |value| unsafe { msg_send![&value, integerValue] });
    (duration, curve)
}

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

pub struct KeyboardFieldState {
    owner: Weak<WinitView>,
    // What the field holds, as last read, which a change UIKit makes otherwise than by a key is
    // told by; and whether a key's own change is being made, which the key has told already.
    typed: RefCell<String>,
    keying: Cell<bool>,
    done_bar: RefCell<Option<Retained<UIToolbar>>>,
}

declare_class!(
    /// A hidden text field the on-screen keyboard is shown for, as UIKit shows one for a text
    /// field: its kind, secure entry, Done and AutoFill are a text field's own, which UIKit makes
    /// for, where a view of its own that only takes keys (`UIKeyInput`) is not. What is typed into
    /// it is the window's keys, as keys typed into the view are. AbyssEngine's
    /// (rust/patches/README.md).
    pub(crate) struct KeyboardField;

    unsafe impl ClassType for KeyboardField {
        #[inherits(UIControl, UIView, UIResponder, NSObject)]
        type Super = UITextField;
        type Mutability = mutability::MainThreadOnly;
        const NAME: &'static str = "AbyssKeyboardField";
    }

    impl DeclaredClass for KeyboardField {
        type Ivars = KeyboardFieldState;
    }

    unsafe impl KeyboardField {
        // A key: told as it is typed, then made in the field, where the keyboard reads what came
        // before it, for its capitals and suggestions. A line break is the return key, which the
        // field asks its delegate about (`textFieldShouldReturn:`).
        #[method(insertText:)]
        fn insert_text(&self, text: &NSString) {
            if text.to_string() != "\n" {
                if let Some(owner) = self.ivars().owner.load() {
                    owner.handle_insert_text(text);
                }
            }
            self.ivars().keying.set(true);
            let _: () = unsafe { msg_send![super(self), insertText: text] };
            self.ivars().keying.set(false);
            self.remember();
        }

        // Delete, told whether the field holds anything or not.
        #[method(deleteBackward)]
        fn delete_backward(&self) {
            if let Some(owner) = self.ivars().owner.load() {
                owner.handle_delete_backward();
            }
            self.ivars().keying.set(true);
            let _: () = unsafe { msg_send![super(self), deleteBackward] };
            self.ivars().keying.set(false);
            self.remember();
        }

        // A change made otherwise than by a key - a suggestion taken, a word composed and
        // committed, dictation, AutoFill - told as what it takes away and what it adds; none while
        // a word is still being composed.
        #[method(abyssTextDidChange:)]
        fn text_did_change(&self, _notification: &NSNotification) {
            if self.ivars().keying.get() || unsafe { self.markedTextRange() }.is_some() {
                return;
            }
            let now = self.held();
            let before = self.ivars().typed.replace(now.clone());
            let Some(owner) = self.ivars().owner.load() else {
                return;
            };
            let kept = before.chars().zip(now.chars()).take_while(|(a, b)| a == b).count();
            for _ in kept..before.chars().count() {
                owner.handle_delete_backward();
            }
            let added: String = now.chars().skip(kept).collect();
            if !added.is_empty() {
                owner.handle_insert_text(&NSString::from_str(&added));
            }
        }

        #[method(abyssDone:)]
        fn done(&self, _sender: Option<&AnyObject>) {
            if let Some(owner) = self.ivars().owner.load() {
                owner.handle_return();
            }
        }
    }

    unsafe impl NSObjectProtocol for KeyboardField {}

    unsafe impl UITextFieldDelegate for KeyboardField {
        #[method(textFieldShouldReturn:)]
        fn should_return(&self, _field: &UITextField) -> bool {
            if let Some(owner) = self.ivars().owner.load() {
                owner.handle_return();
            }
            false
        }
    }
);

impl KeyboardField {
    fn new(mtm: MainThreadMarker, owner: &WinitView) -> Retained<Self> {
        let this = mtm.alloc().set_ivars(KeyboardFieldState {
            owner: Weak::new(owner),
            typed: RefCell::new(String::new()),
            keying: Cell::new(false),
            done_bar: RefCell::new(None),
        });
        let zero = CGRect::new(CGPoint::ZERO, CGSize::new(0.0, 0.0));
        let this: Retained<Self> = unsafe { msg_send_id![super(this), initWithFrame: zero] };
        this.setHidden(true);
        unsafe {
            this.setDelegate(Some(ProtocolObject::from_ref(&*this)));
            NSNotificationCenter::defaultCenter().addObserver_selector_name_object(
                &this,
                sel!(abyssTextDidChange:),
                Some(UITextFieldTextDidChangeNotification),
                Some(&this),
            );
        }
        this
    }

    /// Makes the field one the keyboard shows `keyboard` for, before it is the first responder,
    /// as UIKit reads a field's traits and accessory as it becomes one; and empty, so the
    /// keyboard starts from no text, as the field it types into is told what changes alone.
    fn prepare(&self, keyboard: ScreenKeyboard) {
        let kind = match keyboard {
            ScreenKeyboard::Text | ScreenKeyboard::Password => UIKeyboardType::Default,
            ScreenKeyboard::Number | ScreenKeyboard::Pin => UIKeyboardType::NumberPad,
            ScreenKeyboard::Decimal => UIKeyboardType::DecimalPad,
            ScreenKeyboard::NumbersAndPunctuation => UIKeyboardType::NumbersAndPunctuation,
            ScreenKeyboard::Phone => UIKeyboardType::PhonePad,
            ScreenKeyboard::Email => UIKeyboardType::EmailAddress,
            ScreenKeyboard::Url => UIKeyboardType::URL,
        };
        let secure = matches!(keyboard, ScreenKeyboard::Password | ScreenKeyboard::Pin);
        let plain = secure || matches!(keyboard, ScreenKeyboard::Email | ScreenKeyboard::Url);
        unsafe {
            self.setKeyboardType(kind);
            self.setReturnKeyType(UIReturnKeyType::UIReturnKeyDone);
            self.setSecureTextEntry(secure);
            // A password's, which AutoFill offers the player's passwords for.
            self.setTextContentType(
                (keyboard == ScreenKeyboard::Password).then(|| UITextContentTypePassword),
            );
            self.setAutocapitalizationType(if plain {
                UITextAutocapitalizationType::None
            } else {
                UITextAutocapitalizationType::Sentences
            });
            self.setAutocorrectionType(if plain {
                UITextAutocorrectionType::No
            } else {
                UITextAutocorrectionType::Default
            });
            self.setSpellCheckingType(if plain {
                UITextSpellCheckingType::No
            } else {
                UITextSpellCheckingType::Default
            });
            let bar = has_done_bar(keyboard).then(|| self.done_bar());
            self.setInputAccessoryView(bar.as_deref());
            self.setText(Some(&NSString::new()));
        }
        self.ivars().typed.replace(String::new());
    }

    /// The bar with Done above a pad that has no return key, made once.
    fn done_bar(&self) -> Retained<UIView> {
        let mut bar = self.ivars().done_bar.borrow_mut();
        let bar = bar.get_or_insert_with(|| {
            let mtm = MainThreadMarker::from(self);
            // As tall as sizeToFit makes a bar: UIKit stretches an accessory across the keyboard
            // and keeps its height.
            let frame = CGRect::new(CGPoint::ZERO, CGSize::new(320.0, 44.0));
            let toolbar = unsafe { UIToolbar::initWithFrame(mtm.alloc(), frame) };
            let space = unsafe { UIBarButtonItem::flexibleSpaceItem(mtm) };
            // The system's Done, which UIKit draws and names in the player's language.
            let done = unsafe {
                UIBarButtonItem::initWithBarButtonSystemItem_target_action(
                    mtm.alloc(),
                    UIBarButtonSystemItem::Done,
                    Some(self),
                    Some(sel!(abyssDone:)),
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

    /// What the field holds now.
    fn held(&self) -> String {
        unsafe { self.text() }.map(|text| text.to_string()).unwrap_or_default()
    }

    /// Notes what the field holds after a key, which the key has told already.
    fn remember(&self) {
        self.ivars().typed.replace(self.held());
    }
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
            keyboard_fields: RefCell::new(Vec::new()),
            keyboard_field: Cell::new(0),
            keyboard_from: Cell::new(0.0),
            keyboard_to: Cell::new(0.0),
            keyboard_probe: RefCell::new(None),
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
        // send individual events for each character
        app_state::handle_nonuser_events(
            mtm,
            text.to_string().chars().flat_map(|c| {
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

    /// Shows the keyboard: the text field in use made the first responder, as it is shown.
    pub(crate) fn show_screen_keyboard(&self) {
        let field = self.keyboard_field(self.ivars().keyboard_field.get());
        if !unsafe { field.isFirstResponder() } {
            field.prepare(self.ivars().screen_keyboard.get());
            unsafe { field.becomeFirstResponder() };
        }
    }

    /// Hides the keyboard: neither text field the first responder.
    pub(crate) fn hide_screen_keyboard(&self) {
        for field in self.ivars().keyboard_fields.borrow().iter() {
            if unsafe { field.isFirstResponder() } {
                unsafe { field.resignFirstResponder() };
            }
        }
    }

    /// Sets the keyboard shown while the view takes text; one shown already changes to it as the
    /// other text field, made it, becomes the first responder, as UIKit changes the keyboard
    /// between two of an app's text fields. Never one keyboard changed in place: a responder's
    /// keyboard reloaded while shown (`reloadInputViews`), or closed and shown again, left UIKit's
    /// host of it over the window once it closed, taking every touch (iOS 26.1 in the simulator,
    /// iOS 26.7 on an iPhone 16e).
    pub(crate) fn set_screen_keyboard(&self, keyboard: ScreenKeyboard) {
        if self.ivars().screen_keyboard.replace(keyboard) == keyboard {
            return;
        }
        let shown = self.ivars().keyboard_field.get();
        let showing = self
            .ivars()
            .keyboard_fields
            .borrow()
            .get(shown)
            .is_some_and(|field| unsafe { field.isFirstResponder() });
        if showing {
            let next = 1 - shown;
            let field = self.keyboard_field(next);
            field.prepare(keyboard);
            unsafe { field.becomeFirstResponder() };
            self.ivars().keyboard_field.set(next);
        }
    }

    /// One of the two hidden text fields, made and put in the view the first time it is asked
    /// for, which UIKit needs a field in a window to show a keyboard for.
    fn keyboard_field(&self, at: usize) -> Retained<KeyboardField> {
        let mut fields = self.ivars().keyboard_fields.borrow_mut();
        while fields.len() <= at {
            let field = KeyboardField::new(MainThreadMarker::from(self), self);
            unsafe { self.addSubview(&field) };
            fields.push(field);
        }
        Retained::clone(&fields[at])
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

    /// How far up from the view's bottom the on-screen keyboard reaches, in points, and where its
    /// slide goes: where UIKit has the unseen view now along the keyboard's curve, as far between
    /// the slide's two ends as the keyboard is.
    pub(crate) fn screen_keyboard_height(&self) -> ScreenKeyboardHeight {
        let (from, to) = (self.ivars().keyboard_from.get(), self.ivars().keyboard_to.get());
        let still = ScreenKeyboardHeight { now: to as f64, to: to as f64, progress: 1.0 };
        let probe = self.ivars().keyboard_probe.borrow().clone();
        let Some(probe) = probe.filter(|_| from != to) else {
            return still;
        };
        // The presentation layer is the layer as shown now, mid-animation; none before it is
        // first shown, when the layer itself is where it ends.
        let y = unsafe {
            let layer: Retained<AnyObject> = msg_send_id![&probe, layer];
            let shown: Option<Retained<AnyObject>> = msg_send_id![&layer, presentationLayer];
            let frame: CGRect = msg_send![shown.as_deref().unwrap_or(&layer), frame];
            frame.origin.y
        };
        let progress = ((y - from) / (to - from)).clamp(0.0, 1.0);
        if progress >= 1.0 {
            self.ivars().keyboard_from.set(to);
            return still;
        }
        ScreenKeyboardHeight {
            now: (from + (to - from) * progress) as f64,
            to: to as f64,
            progress: progress as f64,
        }
    }

    /// Follows the keyboard's slide to `to` points up, as long and along the curve UIKit gives it
    /// in `notification`: the unseen view is moved from where the keyboard is to `to` by UIKit's
    /// own animation, which its curve number, private as the keyboard's 7 is, names.
    fn slide_screen_keyboard(&self, to: CGFloat, notification: &NSNotification) {
        if to == self.ivars().keyboard_to.get() {
            return;
        }
        let from = self.screen_keyboard_height().now as CGFloat;
        self.ivars().keyboard_from.set(from);
        self.ivars().keyboard_to.set(to);
        let (duration, curve) = animation_in(notification);
        let probe = self.keyboard_probe();
        let place = |y: CGFloat| CGRect::new(CGPoint::new(0.0, y), CGSize::new(1.0, 1.0));
        // From where the keyboard is at once, as the notification can come inside UIKit's own
        // animation, which would otherwise carry this too.
        let start = RcBlock::new({
            let probe = probe.clone();
            move || probe.setFrame(place(from))
        });
        let end = RcBlock::new(move || probe.setFrame(place(to)));
        // UIViewAnimationOptionCurve is the curve's number moved up 16 bits (UIView.h).
        let options = (curve.max(0) as NSUInteger) << 16;
        let completion: Option<&Block<dyn Fn(Bool)>> = None;
        unsafe {
            let _: () = msg_send![UIView::class(), performWithoutAnimation: &*start];
            let _: () = msg_send![
                UIView::class(),
                animateWithDuration: duration,
                delay: 0.0f64,
                options: options,
                animations: &*end,
                completion: completion
            ];
        }
    }

    /// The unseen view the keyboard's slide is followed by, made and put in the view once: a point
    /// that takes no touch.
    fn keyboard_probe(&self) -> Retained<UIView> {
        let mut probe = self.ivars().keyboard_probe.borrow_mut();
        let probe = probe.get_or_insert_with(|| {
            let mtm = MainThreadMarker::from(self);
            let made = UIView::initWithFrame(
                mtm.alloc(),
                CGRect::new(CGPoint::ZERO, CGSize::new(1.0, 1.0)),
            );
            unsafe {
                made.setAlpha(0.0);
                made.setUserInteractionEnabled(false);
                self.addSubview(&made);
            }
            made
        });
        Retained::clone(probe)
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
