using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using UnityEngine.InputSystem;

namespace Stagecraft
{
    public static class XrValidationErrorCodes
    {
        public const string NullPlan = "NULL_PLAN";
        public const string InvalidSchemaVersion = "INVALID_SCHEMA_VERSION";
        public const string MissingPlanId = "MISSING_PLAN_ID";
        public const string EmptyActions = "EMPTY_ACTIONS";
        public const string NullAction = "NULL_ACTION";
        public const string MissingActionId = "MISSING_ACTION_ID";
        public const string DuplicateActionId = "DUPLICATE_ACTION_ID";
        public const string InvalidActionType = "INVALID_ACTION_TYPE";
        public const string InvalidDriverMode = "INVALID_DRIVER_MODE";
        public const string InvalidTimeout = "INVALID_TIMEOUT";
        public const string EmptyObjectRef = "EMPTY_OBJECT_REF";
        public const string IncompatibleDriverMode = "INCOMPATIBLE_DRIVER_MODE";
        public const string MissingRequiredRef = "MISSING_REQUIRED_REF";
        public const string UnknownParameter = "UNKNOWN_PARAMETER";
        public const string InvalidParameterValue = "INVALID_PARAMETER_VALUE";
        public const string MissingRequiredParameter = "MISSING_REQUIRED_PARAMETER";
    }

    [Serializable]
    public class XrValidationIssue
    {
        public string code;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? actionIndex;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string actionId;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string field;
        public string message;
    }

    [Serializable]
    public class XrPlanValidationResult
    {
        public List<XrValidationIssue> errors = new List<XrValidationIssue>();

        public bool IsValid => errors == null || errors.Count == 0;

        public string ToJson()
        {
            return JsonConvert.SerializeObject(this, Formatting.Indented);
        }
    }

    public interface IPlanValidator
    {
        XrPlanValidationResult Validate(XrActionPlan plan);
    }

    public class PlanValidator : IPlanValidator
    {
        enum ParameterType
        {
            PositiveFloat,
            NonNegativeFloat,
            Vector3,
            Bool,
            Key,
            NonEmptyString,
            AnyString
        }

        readonly struct ActionContext
        {
            public readonly XrPlanValidationResult Result;
            public readonly int Index;
            public readonly string ActionId;
            public readonly XrActionSpec Action;

            public ActionContext(XrPlanValidationResult result, int index, string actionId, XrActionSpec action)
            {
                Result = result;
                Index = index;
                ActionId = actionId;
                Action = action;
            }

            public void AddError(string code, string field, string message)
            {
                Result.errors.Add(new XrValidationIssue
                {
                    code = code,
                    actionIndex = Index,
                    actionId = ActionId,
                    field = field,
                    message = message
                });
            }
        }

        static readonly Dictionary<XrActionKind, Dictionary<string, ParameterType>> s_AllowedParameters =
            new Dictionary<XrActionKind, Dictionary<string, ParameterType>>
            {
                [XrActionKind.NavigateTo] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["moveSpeed"] = ParameterType.PositiveFloat,
                    ["interactionAngle"] = ParameterType.NonNegativeFloat,
                    ["interactionDistance"] = ParameterType.NonNegativeFloat
                },
                [XrActionKind.MoveControllerTo] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["speed"] = ParameterType.PositiveFloat,
                    ["threshold"] = ParameterType.NonNegativeFloat,
                    ["selectHeld"] = ParameterType.Bool,
                    ["keyboardFallback"] = ParameterType.Bool
                },
                [XrActionKind.SelectEnter] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["keyboardFallback"] = ParameterType.Bool
                },
                [XrActionKind.SelectExit] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["keyboardFallback"] = ParameterType.Bool
                },
                [XrActionKind.Activate] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["selectHeld"] = ParameterType.Bool,
                    ["keyboardFallback"] = ParameterType.Bool
                },
                [XrActionKind.Deactivate] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["keyboardFallback"] = ParameterType.Bool
                },
                [XrActionKind.MoveController] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["delta"] = ParameterType.Vector3,
                    ["duration"] = ParameterType.NonNegativeFloat,
                    ["keyFallback"] = ParameterType.Key,
                    ["keyboardFallback"] = ParameterType.Bool
                },
                [XrActionKind.RotateController] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["eulerDelta"] = ParameterType.Vector3,
                    ["duration"] = ParameterType.NonNegativeFloat,
                    ["keyFallback"] = ParameterType.Key,
                    ["keyboardFallback"] = ParameterType.Bool
                },
                [XrActionKind.Wait] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["duration"] = ParameterType.NonNegativeFloat,
                    ["keyFallback"] = ParameterType.Key,
                    ["keyboardFallback"] = ParameterType.Bool
                },
                [XrActionKind.AssertEventFired] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["eventType"] = ParameterType.NonEmptyString
                },
                [XrActionKind.AssertTransformChanged] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["startPosition"] = ParameterType.Vector3,
                    ["startEuler"] = ParameterType.Vector3,
                    ["positionTolerance"] = ParameterType.NonNegativeFloat,
                    ["angleTolerance"] = ParameterType.NonNegativeFloat
                },
                [XrActionKind.AssertPropertyChanged] = new Dictionary<string, ParameterType>(StringComparer.Ordinal)
                {
                    ["component"] = ParameterType.NonEmptyString,
                    ["property"] = ParameterType.NonEmptyString,
                    ["initialValue"] = ParameterType.AnyString
                }
            };

        public XrPlanValidationResult Validate(XrActionPlan plan)
        {
            var result = new XrPlanValidationResult();

            if (plan == null)
            {
                AddPlanError(result, XrValidationErrorCodes.NullPlan, null, "Action plan cannot be null.");
                return result;
            }

            if (plan.schemaVersion != XrActionPlan.CurrentSchemaVersion)
            {
                AddPlanError(result, XrValidationErrorCodes.InvalidSchemaVersion, "schemaVersion", XrActionPlan.UnsupportedSchemaMessage(plan.schemaVersion));
            }

            if (string.IsNullOrWhiteSpace(plan.planId))
            {
                AddPlanError(result, XrValidationErrorCodes.MissingPlanId, "planId", "Action plan must have a non-empty planId.");
            }

            if (plan.actions == null || plan.actions.Count == 0)
            {
                AddPlanError(result, XrValidationErrorCodes.EmptyActions, "actions", "Action plan must contain at least one action.");
                return result;
            }

            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var hasStickyTarget = false;
            var hasStickyController = false;

            for (var i = 0; i < plan.actions.Count; i++)
            {
                var action = plan.actions[i];
                if (action == null)
                {
                    result.errors.Add(new XrValidationIssue
                    {
                        code = XrValidationErrorCodes.NullAction,
                        actionIndex = i,
                        message = $"Action at index {i} cannot be null."
                    });
                    continue;
                }

                var actionId = string.IsNullOrWhiteSpace(action.id) ? null : action.id;
                var ctx = new ActionContext(result, i, actionId, action);

                if (actionId == null)
                    ctx.AddError(XrValidationErrorCodes.MissingActionId, "id", $"Action at index {i} must have a non-empty id.");
                else if (!seenIds.Add(actionId))
                    ctx.AddError(XrValidationErrorCodes.DuplicateActionId, "id", $"Duplicate action id '{actionId}'.");

                var typeValid = Enum.IsDefined(typeof(XrActionKind), action.type);
                if (!typeValid)
                    ctx.AddError(XrValidationErrorCodes.InvalidActionType, "type", $"Undefined action type '{action.type}'.");

                var driverModeValid = !action.driverMode.HasValue || Enum.IsDefined(typeof(XrDriverMode), action.driverMode.Value);
                if (!driverModeValid)
                    ctx.AddError(XrValidationErrorCodes.InvalidDriverMode, "driverMode", $"Undefined driverMode '{action.driverMode}'.");

                if (float.IsNaN(action.timeoutSeconds) || float.IsInfinity(action.timeoutSeconds) || action.timeoutSeconds <= 0f)
                    ctx.AddError(XrValidationErrorCodes.InvalidTimeout, "timeoutSeconds", $"timeoutSeconds must be a finite number greater than 0, got {action.timeoutSeconds}.");

                var hasActionTarget = action.target != null && HasAnyIdentifier(action.target);
                if (action.target != null && !hasActionTarget)
                    ctx.AddError(XrValidationErrorCodes.EmptyObjectRef, "target", "target reference must specify at least one identifier (stagecraftId, vektorId, intenXionId, scenePath, or name).");

                var hasActionController = action.controller != null && HasAnyIdentifier(action.controller);
                if (action.controller != null && !hasActionController)
                    ctx.AddError(XrValidationErrorCodes.EmptyObjectRef, "controller", "controller reference must specify at least one identifier (stagecraftId, vektorId, intenXionId, scenePath, or name).");

                if (hasActionTarget)
                    hasStickyTarget = true;
                if (hasActionController)
                    hasStickyController = true;

                if (typeValid)
                {
                    ValidateParameters(ctx);

                    if (driverModeValid)
                    {
                        var resolvedDriverMode = ResolveDriverMode(action);
                        ValidateDriverModeCompatibility(ctx, resolvedDriverMode);
                        ValidateRequiredReferences(ctx, resolvedDriverMode, hasActionTarget, hasStickyTarget, hasStickyController);
                    }
                }
            }

            return result;
        }

        static void ValidateDriverModeCompatibility(ActionContext ctx, XrDriverMode driverMode)
        {
            switch (ctx.Action.type)
            {
                case XrActionKind.NavigateTo:
                    if (driverMode != XrDriverMode.DirectTransform)
                        ctx.AddError(XrValidationErrorCodes.IncompatibleDriverMode, "driverMode", "NavigateTo requires driverMode DirectTransform.");
                    break;
                case XrActionKind.MoveControllerTo:
                    if (driverMode != XrDriverMode.DirectTransform && driverMode != XrDriverMode.XRDeviceSimulatorKeyboard)
                        ctx.AddError(XrValidationErrorCodes.IncompatibleDriverMode, "driverMode", "MoveControllerTo requires driverMode DirectTransform or XRDeviceSimulatorKeyboard.");
                    break;
                case XrActionKind.SelectEnter:
                case XrActionKind.SelectExit:
                case XrActionKind.Activate:
                case XrActionKind.Deactivate:
                    if (driverMode != XrDriverMode.XRInteractionManager && driverMode != XrDriverMode.XRDeviceSimulatorKeyboard)
                        ctx.AddError(XrValidationErrorCodes.IncompatibleDriverMode, "driverMode", $"{ctx.Action.type} requires driverMode XRInteractionManager or XRDeviceSimulatorKeyboard.");
                    break;
                case XrActionKind.MoveController:
                case XrActionKind.RotateController:
                    if (driverMode == XrDriverMode.XRDeviceSimulatorKeyboard)
                    {
                        if (!TryGetParameter(ctx.Action, "keyFallback", out var keyValue) || !TryParseKey(keyValue, out _))
                            ctx.AddError(XrValidationErrorCodes.IncompatibleDriverMode, "driverMode", $"{ctx.Action.type} with XRDeviceSimulatorKeyboard requires a valid keyFallback parameter.");
                    }
                    else if (driverMode != XrDriverMode.DirectTransform)
                    {
                        ctx.AddError(XrValidationErrorCodes.IncompatibleDriverMode, "driverMode", $"{ctx.Action.type} requires driverMode DirectTransform or XRDeviceSimulatorKeyboard with keyFallback.");
                    }
                    break;
            }
        }

        static void ValidateRequiredReferences(ActionContext ctx, XrDriverMode driverMode, bool hasActionTarget, bool hasStickyTarget, bool hasStickyController)
        {
            switch (ctx.Action.type)
            {
                case XrActionKind.NavigateTo:
                case XrActionKind.MoveControllerTo:
                    if (!hasActionTarget)
                        ctx.AddError(XrValidationErrorCodes.MissingRequiredRef, "target", $"{ctx.Action.type} requires an explicit target reference.");
                    if (!hasStickyController)
                        ctx.AddError(XrValidationErrorCodes.MissingRequiredRef, "controller", $"{ctx.Action.type} requires a controller reference on this action or an earlier action.");
                    break;
                case XrActionKind.SelectEnter:
                case XrActionKind.SelectExit:
                case XrActionKind.Activate:
                case XrActionKind.Deactivate:
                    if (driverMode == XrDriverMode.XRInteractionManager && ctx.Action.driverMode.HasValue)
                    {
                        if (!hasStickyTarget)
                            ctx.AddError(XrValidationErrorCodes.MissingRequiredRef, "target", $"{ctx.Action.type} with explicit XRInteractionManager requires a target reference.");
                        if (!hasStickyController)
                            ctx.AddError(XrValidationErrorCodes.MissingRequiredRef, "controller", $"{ctx.Action.type} with explicit XRInteractionManager requires a controller reference.");
                    }
                    break;
                case XrActionKind.MoveController:
                case XrActionKind.RotateController:
                    if (driverMode == XrDriverMode.DirectTransform && !hasStickyController)
                        ctx.AddError(XrValidationErrorCodes.MissingRequiredRef, "controller", $"{ctx.Action.type} with DirectTransform requires a controller reference.");
                    break;
                case XrActionKind.AssertTransformChanged:
                case XrActionKind.AssertPropertyChanged:
                    if (!hasStickyTarget)
                        ctx.AddError(XrValidationErrorCodes.MissingRequiredRef, "target", $"{ctx.Action.type} requires a target reference.");
                    break;
            }
        }

        static void ValidateParameters(ActionContext ctx)
        {
            var action = ctx.Action;
            if (s_AllowedParameters.TryGetValue(action.type, out var allowed) && action.parameters != null)
            {
                foreach (var kvp in action.parameters)
                {
                    if (!allowed.TryGetValue(kvp.Key, out var paramType))
                    {
                        ctx.AddError(XrValidationErrorCodes.UnknownParameter, $"parameters.{kvp.Key}", $"Parameter '{kvp.Key}' is not allowed on action type '{action.type}'.");
                        continue;
                    }

                    if (!IsValidParameterValue(kvp.Value, paramType, out var reason))
                        ctx.AddError(XrValidationErrorCodes.InvalidParameterValue, $"parameters.{kvp.Key}", $"Parameter '{kvp.Key}' {reason}");
                }
            }

            if (action.type == XrActionKind.AssertPropertyChanged)
            {
                if (!TryGetParameter(action, "component", out _))
                    ctx.AddError(XrValidationErrorCodes.MissingRequiredParameter, "parameters.component", "AssertPropertyChanged requires a non-empty 'component' parameter.");
                if (!TryGetParameter(action, "property", out _))
                    ctx.AddError(XrValidationErrorCodes.MissingRequiredParameter, "parameters.property", "AssertPropertyChanged requires a non-empty 'property' parameter.");
            }
        }

        static bool IsValidParameterValue(string value, ParameterType type, out string reason)
        {
            reason = null;
            switch (type)
            {
                case ParameterType.PositiveFloat:
                    if (!TryParseFiniteFloat(value, out var posFloat) || posFloat <= 0f)
                    {
                        reason = $"must be a finite number greater than 0, got '{value}'.";
                        return false;
                    }
                    return true;
                case ParameterType.NonNegativeFloat:
                    if (!TryParseFiniteFloat(value, out var nonNegFloat) || nonNegFloat < 0f)
                    {
                        reason = $"must be a finite number greater than or equal to 0, got '{value}'.";
                        return false;
                    }
                    return true;
                case ParameterType.Vector3:
                    if (!TryParseVector3(value))
                    {
                        reason = $"must be a comma-separated 3D vector of finite numbers (x,y,z), got '{value}'.";
                        return false;
                    }
                    return true;
                case ParameterType.Bool:
                    if (string.IsNullOrEmpty(value) || !bool.TryParse(value, out _))
                    {
                        reason = $"must be a boolean ('true' or 'false'), got '{value}'.";
                        return false;
                    }
                    return true;
                case ParameterType.Key:
                    if (!TryParseKey(value, out _))
                    {
                        reason = $"must be a valid Unity InputSystem Key name, got '{value}'.";
                        return false;
                    }
                    return true;
                case ParameterType.NonEmptyString:
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        reason = "must be a non-empty string.";
                        return false;
                    }
                    return true;
                case ParameterType.AnyString:
                    return true;
                default:
                    return true;
            }
        }

        static bool TryParseFiniteFloat(string value, out float parsed)
        {
            if (!string.IsNullOrWhiteSpace(value) &&
                float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) &&
                !float.IsNaN(parsed) && !float.IsInfinity(parsed))
            {
                return true;
            }

            parsed = 0f;
            return false;
        }

        static bool TryParseVector3(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;

            var pieces = value.Split(',');
            if (pieces.Length != 3)
                return false;

            return TryParseFiniteFloat(pieces[0], out _) &&
                   TryParseFiniteFloat(pieces[1], out _) &&
                   TryParseFiniteFloat(pieces[2], out _);
        }

        static XrDriverMode ResolveDriverMode(XrActionSpec action)
        {
            if (TryGetParameter(action, "keyboardFallback", out var fallbackValue) && bool.TryParse(fallbackValue, out var useKeyboard) && useKeyboard)
                return XrDriverMode.XRDeviceSimulatorKeyboard;

            if (action.driverMode.HasValue)
                return action.driverMode.Value;

            if (action.type == XrActionKind.SelectEnter || action.type == XrActionKind.SelectExit ||
                action.type == XrActionKind.Activate || action.type == XrActionKind.Deactivate)
            {
                return XrDriverMode.XRInteractionManager;
            }

            return XrDriverMode.DirectTransform;
        }

        static bool HasAnyIdentifier(XrObjectRef reference)
        {
            return !string.IsNullOrWhiteSpace(reference.stagecraftId) ||
                   !string.IsNullOrWhiteSpace(reference.vektorId) ||
                   !string.IsNullOrWhiteSpace(reference.intenXionId) ||
                   !string.IsNullOrWhiteSpace(reference.scenePath) ||
                   !string.IsNullOrWhiteSpace(reference.name);
        }

        static bool TryGetParameter(XrActionSpec action, string key, out string value)
        {
            if (action.parameters != null && action.parameters.TryGetValue(key, out value))
                return true;

            value = null;
            return false;
        }

        static bool TryParseKey(string value, out Key key)
        {
            if (!string.IsNullOrEmpty(value) && Enum.TryParse(value, out key) && Enum.IsDefined(typeof(Key), key) && key != Key.None)
                return true;

            key = Key.None;
            return false;
        }

        static void AddPlanError(XrPlanValidationResult result, string code, string field, string message)
        {
            result.errors.Add(new XrValidationIssue
            {
                code = code,
                field = field,
                message = message
            });
        }
    }
}
