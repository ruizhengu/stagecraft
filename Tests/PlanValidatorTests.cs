using System.Collections.Generic;
using NUnit.Framework;

namespace Stagecraft
{
    public class PlanValidatorTests
    {
        readonly IPlanValidator m_Validator = new PlanValidator();

        [Test]
        public void ValidMinimalWaitPlanPasses()
        {
            var plan = new XrActionPlan { planId = "wait-smoke" };
            var wait = XrActionSpec.Create(XrActionKind.Wait, "wait-1");
            wait.parameters["duration"] = "0.5";
            plan.actions.Add(wait);

            var result = m_Validator.Validate(plan);

            Assert.IsTrue(result.IsValid);
            Assert.IsEmpty(result.errors);
        }

        [Test]
        public void NullPlanIsRejected()
        {
            var result = m_Validator.Validate(null);

            Assert.IsFalse(result.IsValid);
            Assert.AreEqual(1, result.errors.Count);
            Assert.AreEqual("NULL_PLAN", result.errors[0].code);
            Assert.IsNull(result.errors[0].actionIndex);
        }

        [Test]
        public void UnsupportedSchemaVersionIsRejected()
        {
            var plan = ValidWaitPlan();
            plan.schemaVersion = 99;

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "INVALID_SCHEMA_VERSION", null, "schemaVersion"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void MissingPlanIdIsRejected(string planId)
        {
            var plan = ValidWaitPlan();
            plan.planId = planId;

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "MISSING_PLAN_ID", null, "planId"));
        }

        [Test]
        public void EmptyOrNullActionsListIsRejected()
        {
            var emptyPlan = new XrActionPlan { planId = "empty", actions = new List<XrActionSpec>() };
            var nullActionsPlan = new XrActionPlan { planId = "null-actions", actions = null };

            Assert.IsTrue(HasError(m_Validator.Validate(emptyPlan), "EMPTY_ACTIONS", null, "actions"));
            Assert.IsTrue(HasError(m_Validator.Validate(nullActionsPlan), "EMPTY_ACTIONS", null, "actions"));
        }

        [Test]
        public void NullActionElementIsRejected()
        {
            var plan = ValidWaitPlan();
            plan.actions.Add(null);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "NULL_ACTION", 1, null));
        }

        [Test]
        public void MissingAndDuplicateActionIdsAreRejected()
        {
            var plan = new XrActionPlan { planId = "ids" };
            plan.actions.Add(new XrActionSpec { id = "", type = XrActionKind.Wait });
            plan.actions.Add(new XrActionSpec { id = "dup-1", type = XrActionKind.Wait });
            plan.actions.Add(new XrActionSpec { id = "dup-1", type = XrActionKind.Wait });

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "MISSING_ACTION_ID", 0, "id"));
            Assert.IsTrue(HasError(result, "DUPLICATE_ACTION_ID", 2, "id"));
        }

        [Test]
        public void UndefinedActionTypeAndDriverModeAreRejected()
        {
            var plan = new XrActionPlan { planId = "bad-enums" };
            plan.actions.Add(new XrActionSpec { id = "a1", type = (XrActionKind)999 });
            var badDriver = new XrActionSpec { id = "a2", type = XrActionKind.Wait, driverMode = (XrDriverMode)999 };
            badDriver.parameters["unknownParam"] = "1";
            plan.actions.Add(badDriver);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, XrValidationErrorCodes.InvalidActionType, 0, "type"));
            Assert.IsTrue(HasError(result, XrValidationErrorCodes.InvalidDriverMode, 1, "driverMode"));
            Assert.IsTrue(HasError(result, XrValidationErrorCodes.UnknownParameter, 1, "parameters.unknownParam"));
        }

        [TestCase(0f)]
        [TestCase(-2.5f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InvalidTimeoutSecondsIsRejected(float timeout)
        {
            var plan = ValidWaitPlan();
            plan.actions[0].timeoutSeconds = timeout;

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "INVALID_TIMEOUT", 0, "timeoutSeconds"));
        }

        [Test]
        public void EmptyObjectRefIsRejected()
        {
            var plan = new XrActionPlan { planId = "empty-ref" };
            var action = XrActionSpec.Create(XrActionKind.NavigateTo, "nav-1");
            action.target = new XrObjectRef { name = "   " };
            action.controller = new XrObjectRef();
            plan.actions.Add(action);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "EMPTY_OBJECT_REF", 0, "target"));
            Assert.IsTrue(HasError(result, "EMPTY_OBJECT_REF", 0, "controller"));
        }

        [TestCase(XrActionKind.NavigateTo, XrDriverMode.XRInteractionManager)]
        [TestCase(XrActionKind.NavigateTo, XrDriverMode.XRDeviceSimulatorKeyboard)]
        [TestCase(XrActionKind.MoveControllerTo, XrDriverMode.XRInteractionManager)]
        [TestCase(XrActionKind.SelectEnter, XrDriverMode.DirectTransform)]
        [TestCase(XrActionKind.SelectExit, XrDriverMode.DirectTransform)]
        [TestCase(XrActionKind.Activate, XrDriverMode.DirectTransform)]
        [TestCase(XrActionKind.Deactivate, XrDriverMode.DirectTransform)]
        [TestCase(XrActionKind.MoveController, XrDriverMode.XRInteractionManager)]
        [TestCase(XrActionKind.RotateController, XrDriverMode.XRInteractionManager)]
        public void IncompatibleDriverModeIsRejected(XrActionKind kind, XrDriverMode mode)
        {
            var plan = new XrActionPlan { planId = "bad-driver" };
            var action = XrActionSpec.Create(kind, "act-1");
            action.driverMode = mode;
            action.target = new XrObjectRef { stagecraftId = "tgt-1" };
            action.controller = new XrObjectRef { stagecraftId = "ctrl-1" };
            plan.actions.Add(action);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "INCOMPATIBLE_DRIVER_MODE", 0, "driverMode"));
        }

        [TestCase(XrActionKind.MoveController)]
        [TestCase(XrActionKind.RotateController)]
        public void KeyboardMoveOrRotateWithoutKeyFallbackIsRejected(XrActionKind kind)
        {
            var plan = new XrActionPlan { planId = "missing-key-fallback" };
            var action = XrActionSpec.Create(kind, "act-1");
            action.driverMode = XrDriverMode.XRDeviceSimulatorKeyboard;
            plan.actions.Add(action);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "INCOMPATIBLE_DRIVER_MODE", 0, "driverMode"));
        }

        [Test]
        public void KeyboardMoveWithValidKeyFallbackPasses()
        {
            var plan = new XrActionPlan { planId = "keyboard-move" };
            var action = XrActionSpec.Create(XrActionKind.MoveController, "move-1");
            action.parameters["keyboardFallback"] = "true";
            action.parameters["keyFallback"] = "W";
            action.parameters["duration"] = "0.5";
            plan.actions.Add(action);

            var result = m_Validator.Validate(plan);

            Assert.IsTrue(result.IsValid, result.ToJson());
        }

        [Test]
        public void StickyTargetAndControllerFromPriorActionPassesReadmeFlow()
        {
            var plan = new XrActionPlan { planId = "grab-cube" };

            var move = XrActionSpec.Create(XrActionKind.MoveControllerTo, "move-controller");
            move.driverMode = XrDriverMode.DirectTransform;
            move.target = new XrObjectRef { stagecraftId = "cube-01", name = "Cube Interactable" };
            move.controller = new XrObjectRef { name = "Right Controller" };
            plan.actions.Add(move);

            var grab = XrActionSpec.Create(XrActionKind.SelectEnter, "grab");
            grab.driverMode = XrDriverMode.XRInteractionManager;
            grab.timeoutSeconds = 2f;
            plan.actions.Add(grab);

            var assertMoved = XrActionSpec.Create(XrActionKind.AssertTransformChanged, "assert-moved");
            plan.actions.Add(assertMoved);

            var result = m_Validator.Validate(plan);

            Assert.IsTrue(result.IsValid, result.ToJson());
        }

        [Test]
        public void MissingRequiredTargetOrControllerWithoutPriorActionIsRejected()
        {
            var plan = new XrActionPlan { planId = "missing-refs" };

            var grab = XrActionSpec.Create(XrActionKind.SelectEnter, "grab");
            grab.driverMode = XrDriverMode.XRInteractionManager;
            plan.actions.Add(grab);

            var move = XrActionSpec.Create(XrActionKind.MoveController, "move");
            move.driverMode = XrDriverMode.DirectTransform;
            plan.actions.Add(move);

            var assertTransform = XrActionSpec.Create(XrActionKind.AssertTransformChanged, "assert-transform");
            plan.actions.Add(assertTransform);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "MISSING_REQUIRED_REF", 0, "target"));
            Assert.IsTrue(HasError(result, "MISSING_REQUIRED_REF", 0, "controller"));
            Assert.IsTrue(HasError(result, "MISSING_REQUIRED_REF", 1, "controller"));
            Assert.IsTrue(HasError(result, "MISSING_REQUIRED_REF", 2, "target"));
        }

        [Test]
        public void NavigateToAndMoveControllerToRequireExplicitTarget()
        {
            var plan = new XrActionPlan { planId = "explicit-target" };

            var nav1 = XrActionSpec.Create(XrActionKind.NavigateTo, "nav-1");
            nav1.target = new XrObjectRef { stagecraftId = "cube-01" };
            nav1.controller = new XrObjectRef { name = "XR Origin" };
            plan.actions.Add(nav1);

            var moveWithoutTarget = XrActionSpec.Create(XrActionKind.MoveControllerTo, "move-no-target");
            moveWithoutTarget.driverMode = XrDriverMode.DirectTransform;
            plan.actions.Add(moveWithoutTarget);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "MISSING_REQUIRED_REF", 1, "target"));
            Assert.IsFalse(HasError(result, "MISSING_REQUIRED_REF", 1, "controller"));
        }

        [Test]
        public void AssertEventFiredAndKeyboardInteractionsAllowMissingRefs()
        {
            var plan = new XrActionPlan { planId = "optional-refs" };

            var selectEnter = XrActionSpec.Create(XrActionKind.SelectEnter, "kb-grab");
            selectEnter.driverMode = XrDriverMode.XRDeviceSimulatorKeyboard;
            plan.actions.Add(selectEnter);

            var assertEvent = XrActionSpec.Create(XrActionKind.AssertEventFired, "assert-event");
            plan.actions.Add(assertEvent);

            var result = m_Validator.Validate(plan);

            Assert.IsTrue(result.IsValid, result.ToJson());
        }

        [Test]
        public void UnknownParameterKeysAreRejectedStrictly()
        {
            var plan = new XrActionPlan { planId = "unknown-params" };

            var wait = XrActionSpec.Create(XrActionKind.Wait, "wait-1");
            wait.parameters["duraton"] = "0.5";
            wait.parameters["selectHeld"] = "true";
            plan.actions.Add(wait);

            var nav = XrActionSpec.Create(XrActionKind.NavigateTo, "nav-1");
            nav.target = new XrObjectRef { stagecraftId = "cube-01" };
            nav.controller = new XrObjectRef { name = "XR Origin" };
            nav.parameters["keyboardFallback"] = "false";
            plan.actions.Add(nav);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "UNKNOWN_PARAMETER", 0, "parameters.duraton"));
            Assert.IsTrue(HasError(result, "UNKNOWN_PARAMETER", 0, "parameters.selectHeld"));
            Assert.IsTrue(HasError(result, "UNKNOWN_PARAMETER", 1, "parameters.keyboardFallback"));
        }

        [Test]
        public void SelectHeldAndKeyboardFallbackPassOnConsumingActions()
        {
            var plan = new XrActionPlan { planId = "valid-legacy-params" };

            var moveTo = XrActionSpec.Create(XrActionKind.MoveControllerTo, "move-to");
            moveTo.driverMode = XrDriverMode.XRDeviceSimulatorKeyboard;
            moveTo.target = new XrObjectRef { stagecraftId = "cube-01" };
            moveTo.controller = new XrObjectRef { name = "Right Controller" };
            moveTo.parameters["keyboardFallback"] = "true";
            moveTo.parameters["selectHeld"] = "true";
            plan.actions.Add(moveTo);

            var activate = XrActionSpec.Create(XrActionKind.Activate, "trigger");
            activate.driverMode = XrDriverMode.XRDeviceSimulatorKeyboard;
            activate.parameters["selectHeld"] = "true";
            plan.actions.Add(activate);

            var result = m_Validator.Validate(plan);

            Assert.IsTrue(result.IsValid, result.ToJson());
        }

        [Test]
        public void InvalidParameterValuesAreRejected()
        {
            var plan = new XrActionPlan { planId = "bad-param-values" };

            var nav = XrActionSpec.Create(XrActionKind.NavigateTo, "nav-1");
            nav.target = new XrObjectRef { stagecraftId = "cube-01" };
            nav.controller = new XrObjectRef { name = "XR Origin" };
            nav.parameters["moveSpeed"] = "0";
            nav.parameters["interactionDistance"] = "-1";
            plan.actions.Add(nav);

            var move = XrActionSpec.Create(XrActionKind.MoveController, "move-1");
            move.driverMode = XrDriverMode.DirectTransform;
            move.parameters["delta"] = "1,2";
            move.parameters["duration"] = "abc";
            plan.actions.Add(move);

            var kbMove = XrActionSpec.Create(XrActionKind.MoveController, "kb-move");
            kbMove.driverMode = XrDriverMode.XRDeviceSimulatorKeyboard;
            kbMove.parameters["keyFallback"] = "NotAKey";
            plan.actions.Add(kbMove);

            var activate = XrActionSpec.Create(XrActionKind.Activate, "act-1");
            activate.driverMode = XrDriverMode.XRDeviceSimulatorKeyboard;
            activate.parameters["selectHeld"] = "yes";
            plan.actions.Add(activate);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "INVALID_PARAMETER_VALUE", 0, "parameters.moveSpeed"));
            Assert.IsTrue(HasError(result, "INVALID_PARAMETER_VALUE", 0, "parameters.interactionDistance"));
            Assert.IsTrue(HasError(result, "INVALID_PARAMETER_VALUE", 1, "parameters.delta"));
            Assert.IsTrue(HasError(result, "INVALID_PARAMETER_VALUE", 1, "parameters.duration"));
            Assert.IsTrue(HasError(result, "INVALID_PARAMETER_VALUE", 2, "parameters.keyFallback"));
            Assert.IsTrue(HasError(result, "INVALID_PARAMETER_VALUE", 3, "parameters.selectHeld"));
        }

        [Test]
        public void AssertPropertyChangedRequiresComponentAndProperty()
        {
            var badPlan = new XrActionPlan { planId = "missing-assert-params" };
            var badAssert = XrActionSpec.Create(XrActionKind.AssertPropertyChanged, "assert-1");
            badAssert.target = new XrObjectRef { stagecraftId = "lever-01" };
            badPlan.actions.Add(badAssert);

            var badResult = m_Validator.Validate(badPlan);
            Assert.IsFalse(badResult.IsValid);
            Assert.IsTrue(HasError(badResult, "MISSING_REQUIRED_PARAMETER", 0, "parameters.component"));
            Assert.IsTrue(HasError(badResult, "MISSING_REQUIRED_PARAMETER", 0, "parameters.property"));

            var goodPlan = new XrActionPlan { planId = "valid-assert-params" };
            var goodAssert = XrActionSpec.Create(XrActionKind.AssertPropertyChanged, "assert-1");
            goodAssert.target = new XrObjectRef { stagecraftId = "lever-01" };
            goodAssert.parameters["component"] = "LeverState";
            goodAssert.parameters["property"] = "Value";
            goodAssert.parameters["initialValue"] = "0";
            goodPlan.actions.Add(goodAssert);

            var goodResult = m_Validator.Validate(goodPlan);
            Assert.IsTrue(goodResult.IsValid, goodResult.ToJson());
        }

        [Test]
        public void AssertEventFiredRejectsEmptyEventType()
        {
            var plan = new XrActionPlan { planId = "empty-event-type" };
            var action = XrActionSpec.Create(XrActionKind.AssertEventFired, "assert-1");
            action.parameters["eventType"] = "   ";
            plan.actions.Add(action);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(HasError(result, "INVALID_PARAMETER_VALUE", 0, "parameters.eventType"));
        }

        [Test]
        public void CollectsMultipleErrorsAndSerializesToJson()
        {
            var plan = new XrActionPlan { schemaVersion = 2, planId = "" };
            var a1 = XrActionSpec.Create(XrActionKind.Wait, "dup");
            a1.parameters["unknownKey"] = "1";
            var a2 = XrActionSpec.Create(XrActionKind.Wait, "dup");
            plan.actions.Add(a1);
            plan.actions.Add(a2);

            var result = m_Validator.Validate(plan);

            Assert.IsFalse(result.IsValid);
            Assert.GreaterOrEqual(result.errors.Count, 4);
            Assert.IsTrue(HasError(result, "INVALID_SCHEMA_VERSION", null, "schemaVersion"));
            Assert.IsTrue(HasError(result, "MISSING_PLAN_ID", null, "planId"));
            Assert.IsTrue(HasError(result, "UNKNOWN_PARAMETER", 0, "parameters.unknownKey"));
            Assert.IsTrue(HasError(result, "DUPLICATE_ACTION_ID", 1, "id"));

            var json = result.ToJson();
            StringAssert.Contains(@"""code"": ""UNKNOWN_PARAMETER""", json);
            StringAssert.Contains(@"""actionIndex"": 0", json);
            StringAssert.Contains(@"""actionId"": ""dup""", json);
            StringAssert.Contains(@"""field"": ""parameters.unknownKey""", json);
        }

        [Test]
        public void ObjectRefHasAnyIdentifierChecksAllIdentifierFields()
        {
            Assert.IsFalse(new XrObjectRef().HasAnyIdentifier());
            Assert.IsFalse(new XrObjectRef { name = "   " }.HasAnyIdentifier());
            Assert.IsTrue(new XrObjectRef { stagecraftId = "cube-01" }.HasAnyIdentifier());
            Assert.IsTrue(new XrObjectRef { vektorId = "legacy-1" }.HasAnyIdentifier());
            Assert.IsTrue(new XrObjectRef { intenXionId = "legacy-2" }.HasAnyIdentifier());
            Assert.IsTrue(new XrObjectRef { scenePath = "Root/Cube" }.HasAnyIdentifier());
            Assert.IsTrue(new XrObjectRef { name = "Cube" }.HasAnyIdentifier());
        }

        [Test]
        public void ActionSpecResolveDriverModeMatchesDefaultAndLegacyRules()
        {
            var defaultMove = XrActionSpec.Create(XrActionKind.MoveController, "m1");
            Assert.AreEqual(XrDriverMode.DirectTransform, defaultMove.ResolveDriverMode(out var explicit1));
            Assert.IsFalse(explicit1);

            var defaultSelect = XrActionSpec.Create(XrActionKind.SelectEnter, "s1");
            Assert.AreEqual(XrDriverMode.XRInteractionManager, defaultSelect.ResolveDriverMode(out var explicit2));
            Assert.IsFalse(explicit2);

            var legacyKeyboard = XrActionSpec.Create(XrActionKind.MoveControllerTo, "m2");
            legacyKeyboard.driverMode = XrDriverMode.DirectTransform;
            legacyKeyboard.parameters["keyboardFallback"] = "true";
            Assert.AreEqual(XrDriverMode.XRDeviceSimulatorKeyboard, legacyKeyboard.ResolveDriverMode(out var explicit3));
            Assert.IsTrue(explicit3);
        }

        static XrActionPlan ValidWaitPlan()
        {
            var plan = new XrActionPlan { planId = "valid-plan" };
            var wait = XrActionSpec.Create(XrActionKind.Wait, "wait-1");
            wait.parameters["duration"] = "0.1";
            plan.actions.Add(wait);
            return plan;
        }

        static bool HasError(XrPlanValidationResult result, string code, int? actionIndex = null, string field = null)
        {
            foreach (var error in result.errors)
            {
                if (error.code != code)
                    continue;
                if (actionIndex.HasValue && error.actionIndex != actionIndex)
                    continue;
                if (field != null && error.field != field)
                    continue;
                return true;
            }
            return false;
        }
    }
}
