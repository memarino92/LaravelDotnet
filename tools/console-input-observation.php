<?php
namespace LaravelDotnetReference;
function native($value) {
    if ($value instanceof \Carbon\CarbonInterval) return ['type'=>'interval','years'=>$value->years,'months'=>$value->months,'days'=>$value->dayz,'hours'=>$value->hours,'minutes'=>$value->minutes,'seconds'=>$value->seconds,'microseconds'=>$value->microseconds,'invert'=>$value->invert];
    if ($value instanceof \DateTimeInterface) return ['type'=>'date','value'=>$value->format('Y-m-d\\TH:i:s.uP'),'zone'=>$value->getTimezone()->getName(),'unix'=>$value->format('U.u')];
    if ($value instanceof \Ramsey\Uuid\UuidInterface) return ['type'=>'uuid','value'=>$value->toString()];
    if ($value instanceof \Symfony\Component\Uid\Ulid) return ['type'=>'ulid','value'=>(string)$value];
    if ($value instanceof \UnitEnum) return ['type'=>'enum','class'=>get_class($value),'name'=>$value->name,'backing'=>$value instanceof \BackedEnum ? native($value->value) : null];
    if ($value instanceof \Closure && isset($GLOBALS['queryCallbacks'][$value])) return ['type'=>'callback','calls'=>$GLOBALS['queryCallbacks'][$value]];
    if ($value instanceof ObservedInput) return ['type'=>'command-input','id'=>$value->observationId];
    if ($value instanceof \Illuminate\Contracts\Support\Arrayable && !$value instanceof \Illuminate\Support\Collection) return native($value->toArray());
    if ($value instanceof \Illuminate\Support\Stringable) return ['type'=>'stringable','raw'=>base64_encode((string)$value)];
    if (is_string($value)) return ['type'=>'bytes','raw'=>base64_encode($value)];
    if ($value instanceof \Illuminate\Support\Collection || is_array($value)) {
        $entries=[]; foreach ($value as $key=>$item) $entries[]=['key'=>(string)$key,'value'=>native($item)];
        return ['type'=>$value instanceof \Illuminate\Support\Collection ? 'collection' : 'array','entries'=>$entries];
    }
    return $value;
}
